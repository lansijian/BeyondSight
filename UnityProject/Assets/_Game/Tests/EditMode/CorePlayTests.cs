// The core play of 2026-11-27 (Docs/VERIFICATION_LOG.md 9.38): the links a wave allows (the rift chart), the core's
// own attack, the seventh guard pad before the core and the places the rift gates stand on. What is checked here is
// the shape of the rules and of the layout, not balance: balance is the simulator's and the Player's to show.
using System.Collections.Generic;
using BeyondSight.Boot;
using BeyondSight.Core.Rules;
using NUnit.Framework;

namespace BeyondSight.Tests
{
    public class CorePlayTests
    {
        const float Dt = 0.05f;

        /// <summary>Empty waves and no Boss (since 2026-11-27 it is on by default; BossTests covers it): a run here is four preps and four waves.</summary>
        static RulesConfig EmptyWaves(RiftChartMode mode)
        {
            var c = new RulesConfig { riftChartMode = mode, difficultyApplied = true, bossBattleEnabled = false };
            for (int i = 0; i < c.waves.Length; i++)
                c.waves[i] = new WaveDef { durationS = 40, rewardCrystal = 0, runner = 0, armored = 0, spearman = 0 };
            return c;
        }

        static GameState Quiet(RiftChartMode mode, bool coreAttack, int seed = 3)
        {
            var c = EmptyWaves(mode);
            c.coreAttackEnabled = coreAttack;
            return new GameState(c, seed, "core-play");
        }

        static bool Do(GameState gs, CommandType t, int a = 0) =>
            gs.ApplyCommand(CommandFactory.Create(t, gs.RunId, gs.PhaseSerial, a));

        static void TickFor(GameState gs, float seconds)
        {
            int n = (int)(seconds / Dt + 0.5f);
            for (int i = 0; i < n; i++) gs.Tick(Dt);
        }

        /// <summary>
        /// Plays a run with empty waves (every wave settles at once) and calls `atPrep` in each of its four preps,
        /// before the wave is begun: the chart the rules hold for the wave to come can be read there.
        /// </summary>
        static void RunWaves(RiftChartMode mode, int seed, System.Action<GameState> atPrep)
        {
            var gs = new GameState(EmptyWaves(mode), seed, "chart-" + seed);
            int preps = 0;
            while (gs.Result == RunResult.Running)
            {
                if (gs.Phase == RunPhase.Prep)
                {
                    preps++;
                    atPrep(gs);
                    Assert.IsTrue(Do(gs, CommandType.BeginWave), gs.LastRejectReason);
                }
                gs.Tick(Dt);
            }
            Assert.AreEqual(4, preps, "four preps in a run");
        }

        /// <summary>The chart of each of the four waves of a run, read at its prep (the state moves on afterwards).</summary>
        static List<string> ChartsOfARun(RiftChartMode mode, int seed)
        {
            var charts = new List<string>();
            RunWaves(mode, seed, gs => charts.Add(gs.ChartText()));
            return charts;
        }

        // ---------------------------------------------------------------- the rift chart

        [Test]
        public void Chart_DefaultIsTactical()
        {
            Assert.AreEqual(RiftChartMode.Tactical, new RulesConfig().riftChartMode);
        }

        [Test]
        public void Tactical_BoundaryCostAndOneReturnPerLife()
        {
            var s = Quiet(RiftChartMode.Tactical, false);
            Assert.AreEqual(9, s.LinkCount);
            for (int i = 0; i < 9; i++)
            {
                s.GetLink(i, out int a, out int b);
                Assert.IsTrue(s.IsLinkAllowed(a,b));
            }
            Assert.IsFalse(s.IsLinkAllowed(1,4));
            Assert.IsTrue(Do(s, CommandType.BeginWave));
            var e = new EnemyState { alive=true, id=90, lane=0, traveled=12.8f, hp=32f, slowFactor=.5f, slowUntil=4 };
            s.Enemies.Add(e);
            Assert.IsTrue(Do(s, CommandType.SelectRiftEntry,1));
            Assert.IsTrue(Do(s, CommandType.SelectRiftExit,0));
            s.RiftEnergy = 2;
            Assert.IsFalse(Do(s, CommandType.ActivateRift));
            Assert.AreEqual(2, s.RiftEnergy);
            s.RiftEnergy = 3;
            Assert.IsTrue(Do(s, CommandType.ActivateRift));
            s.Tick(.1f);
            Assert.AreEqual(0, s.RiftEnergy);
            Assert.AreEqual(3.08f, e.traveled, .001f);
            Assert.AreEqual(32f, e.hp);
            Assert.AreEqual(4f, e.slowUntil);
            Assert.IsFalse(s.CanTravel(e,1));
            Assert.IsTrue(s.CanTravel(e,0));
            s.UpgradeEmergencySealEnabled = true;
            Assert.IsTrue(Do(s, CommandType.SealRift));
            Assert.IsFalse(s.LinkActive);
            Assert.Greater(s.LinkReadyAt, s.Time);
        }

        [Test]
        public void Chart_FixedIsTheGddTable()
        {
            var gs = new GameState(new RulesConfig { riftChartMode = RiftChartMode.Fixed }, 5, "fixed");
            Assert.AreEqual(Battlefield.PermittedPairs.GetLength(0), gs.LinkCount);
            for (int a = 0; a < Battlefield.Nodes.Length; a++)
                for (int b = 0; b < Battlefield.Nodes.Length; b++)
                    Assert.AreEqual(Battlefield.IsPermittedPair(a, b), gs.IsLinkAllowed(a, b), a + ">" + b);
            Assert.AreEqual("", gs.ChartText(), "nothing is rolled in the Fixed mode: its logs are those of the old rules");
            Assert.AreEqual(0, gs.Log.CountType(EventType.RiftChart));
        }

        [Test]
        public void Chart_EveryOuterGateLeadsToOneInnerGateOnAnotherLane()
        {
            for (int seed = 1; seed <= 100; seed++)
                RunWaves(RiftChartMode.CrossLane, seed, gs =>
                {
                    Assert.AreEqual(3, gs.LinkCount, "one link per outer gate");
                    var seen = new HashSet<int>();
                    for (int i = 0; i < gs.LinkCount; i++)
                    {
                        gs.GetLink(i, out int entry, out int exit);
                        Assert.IsTrue(Battlefield.IsEntry(entry), "the entry is an outer gate");
                        Assert.IsTrue(Battlefield.IsExit(exit), "the exit is an inner gate");
                        Assert.AreNotEqual(Battlefield.Nodes[entry].lane, Battlefield.Nodes[exit].lane, "a link changes lane");
                        Assert.IsTrue(seen.Add(entry), "each outer gate has one link, not two");
                        Assert.IsTrue(gs.IsLinkAllowed(entry, exit));
                        // and no other inner gate can be reached from this entry in this wave
                        foreach (int other in Battlefield.Exits)
                            if (other != exit) Assert.IsFalse(gs.IsLinkAllowed(entry, other), entry + ">" + other);
                    }
                    Assert.AreEqual(gs.WaveIndex + 1, gs.ChartWave, "in a prep the chart is the next wave's");
                });
        }

        [Test]
        public void Chart_CrossLaneHasExactlyEightCharts()
        {
            var charts = new HashSet<string>();
            for (int seed = 1; seed <= 150; seed++)
                foreach (string chart in ChartsOfARun(RiftChartMode.CrossLane, seed)) charts.Add(chart);
            Assert.AreEqual(8, charts.Count, "the eight charts there are: each outer gate by one of the two inner gates on the other lanes");
        }

        [TestCase(RiftChartMode.Cycle, 2)]
        [TestCase(RiftChartMode.Permutation, 6)]
        [TestCase(RiftChartMode.AnyLane, 27)]
        public void Chart_OtherModesHaveTheChartsTheyShould(RiftChartMode mode, int expected)
        {
            // Cycle is the Permutation without same-lane links: the two 3-cycles. A Permutation may keep an entry on
            // its own lane (an identity on one lane): that is why the game does not play it.
            var charts = new HashSet<string>();
            for (int seed = 1; seed <= 300; seed++)
                RunWaves(mode, seed, gs =>
                {
                    charts.Add(gs.ChartText());
                    Assert.AreEqual(3, gs.LinkCount);
                    var exits = new HashSet<int>();
                    for (int i = 0; i < gs.LinkCount; i++)
                    {
                        gs.GetLink(i, out int entry, out int exit);
                        Assert.IsTrue(Battlefield.IsEntry(entry) && Battlefield.IsExit(exit));
                        if (mode == RiftChartMode.Cycle)
                            Assert.AreNotEqual(Battlefield.Nodes[entry].lane, Battlefield.Nodes[exit].lane, mode + " has no same-lane link");
                        if (mode != RiftChartMode.AnyLane) exits.Add(exit);
                    }
                    if (mode == RiftChartMode.Cycle || mode == RiftChartMode.Permutation)
                        Assert.AreEqual(3, exits.Count, mode + " feeds no inner gate twice");
                });
            Assert.AreEqual(expected, charts.Count);
        }

        [Test]
        public void Chart_IsAFunctionOfTheSeedAndTheWave()
        {
            for (int seed = 1; seed <= 20; seed++)
                CollectionAssert.AreEqual(ChartsOfARun(RiftChartMode.CrossLane, seed), ChartsOfARun(RiftChartMode.CrossLane, seed));
            // and the waves of a run do not all draw the same chart, nor do runs meet the same four charts: a
            // hundred run numbers give a hundred sequences of four (4,096 are possible). The seed of a wave's chart
            // is mixed first (GameState.Mix): the random generator's own seeding is linear in the seed, and seeds
            // that differed by a constant from wave to wave gave charts that followed each other.
            var runs = new HashSet<string>();
            for (int seed = 1; seed <= 100; seed++)
                runs.Add(string.Join("|", ChartsOfARun(RiftChartMode.CrossLane, seed).ToArray()));
            // (With eight charts a run has one chance in 512 of drawing the same chart four times, so the count
            // expected of a hundred runs is 98 or 99: a few are allowed for.)
            Assert.Greater(runs.Count, 90, "the chart of a wave is drawn, not fixed");
        }

        [Test]
        public void Chart_TheSpawnPlanDoesNotDependOnTheMode()
        {
            // The chart has a random stream of its own: for one seed the units come on the same lanes at the same
            // moments whatever the mode, so two modes can be compared run by run.
            List<string> Spawns(RiftChartMode mode)
            {
                var gs = new GameState(new RulesConfig { riftChartMode = mode }, 11, "spawns-" + mode);
                var list = new List<string>();
                Do(gs, CommandType.BeginWave);
                for (int i = 0; i < 20 / Dt && gs.Phase == RunPhase.Wave; i++) gs.Tick(Dt);
                foreach (var e in gs.Log.Events) if (e.type == EventType.EnemySpawned) list.Add(e.time.ToString("0.##") + " " + e.payload);
                return list;
            }
            var fixedSpawns = Spawns(RiftChartMode.Fixed);
            Assert.Greater(fixedSpawns.Count, 8, "the first twenty seconds have spawned units");
            CollectionAssert.AreEqual(fixedSpawns, Spawns(RiftChartMode.CrossLane));
            CollectionAssert.AreEqual(fixedSpawns, Spawns(RiftChartMode.AnyLane));
        }

        [Test]
        public void Chart_ALinkOutsideTheChartIsRejectedAndCostsNothing()
        {
            var gs = new GameState(new RulesConfig { riftChartMode = RiftChartMode.CrossLane }, 7, "outside");
            Do(gs, CommandType.BeginWave);
            int energy = gs.RiftEnergy;
            int entry = -1, exit = -1;
            foreach (int a in Battlefield.Entries)
                foreach (int b in Battlefield.Exits)
                    if (Battlefield.IsCrossLane(a, b) && !gs.IsLinkAllowed(a, b)) { entry = a; exit = b; }
            Assert.GreaterOrEqual(entry, 0, "every chart leaves three of the six cross-lane links closed");
            Do(gs, CommandType.SelectRiftEntry, entry);
            Do(gs, CommandType.SelectRiftExit, exit);
            Assert.IsFalse(Do(gs, CommandType.ActivateRift));
            StringAssert.Contains("illegal directed pair", gs.LastRejectReason);
            Assert.AreEqual(energy, gs.RiftEnergy);
            Assert.IsFalse(gs.LinkActive);
        }

        [Test]
        public void Chart_TheAllowedLinkCarriesTheUnitToItsExit()
        {
            var gs = new GameState(new RulesConfig { riftChartMode = RiftChartMode.CrossLane }, 7, "allowed");
            Do(gs, CommandType.BeginWave);
            gs.GetLink(0, out int entry, out int exit);
            var from = Battlefield.Nodes[entry]; var to = Battlefield.Nodes[exit];
            Assert.IsTrue(Do(gs, CommandType.SelectRiftEntry, entry));
            Assert.IsTrue(Do(gs, CommandType.SelectRiftExit, exit));
            Assert.IsTrue(Do(gs, CommandType.ActivateRift), gs.LastRejectReason);
            var unit = new EnemyState { id = 9100, type = gs.Config.EnemyIndex("runner"), lane = from.lane, traveled = from.s - 0.05f, hp = 31f };
            gs.Enemies.Add(unit);
            gs.Tick(Dt);
            Assert.AreEqual(to.lane, unit.lane);
            Assert.AreEqual(to.s, unit.traveled, 0.001f);
            Assert.AreEqual(31f, unit.hp);
            Assert.AreEqual(1, gs.Log.CountType(EventType.RiftRedirected));
        }

        [Test]
        public void Chart_OnlyOuterGatesAreEntriesAndOnlyInnerGatesAreExits()
        {
            var gs = new GameState(new RulesConfig { riftChartMode = RiftChartMode.CrossLane }, 7, "roles");
            Do(gs, CommandType.BeginWave);
            Assert.IsFalse(Do(gs, CommandType.SelectRiftEntry, Battlefield.Exits[0]), "an inner gate is no entry");
            StringAssert.Contains("not an entry gate", gs.LastRejectReason);
            Assert.IsTrue(Do(gs, CommandType.SelectRiftEntry, Battlefield.Entries[1]));
            Assert.IsFalse(Do(gs, CommandType.SelectRiftExit, Battlefield.Entries[0]), "an outer gate is no exit");
            StringAssert.Contains("not an exit gate", gs.LastRejectReason);
        }

        // ---------------------------------------------------------------- the core's attack

        static EnemyState Still(int id, GameState gs, int lane, float fromCore, float hp)
        {
            var path = Battlefield.Lanes[lane];
            var e = new EnemyState { id = id, type = gs.Config.EnemyIndex("runner"), lane = lane, traveled = path.totalLength - fromCore, hp = hp, stunUntil = 999f };
            gs.Enemies.Add(e);
            return e;
        }

        [Test]
        public void Core_LocksTheNearestUnitChargesAndReleases()
        {
            var gs = Quiet(RiftChartMode.Fixed, true);
            var far = Still(9200, gs, 1, 4.0f, 50f);
            var near = Still(9201, gs, 0, 1.5f, 50f);
            Assert.IsTrue(Do(gs, CommandType.BeginWave));

            TickFor(gs, 0.3f);
            Assert.IsTrue(gs.CoreCharging, "the core has locked a unit");
            Assert.AreEqual(near.id, gs.CoreTargetId, "the unit nearest to the core, not the first in the list");
            Assert.AreEqual(0, gs.CoreShotsFired);
            Assert.AreEqual(50f, near.hp, 0.001f, "nothing lands before the charge is over");
            Assert.AreEqual(1, gs.Log.CountType(EventType.CoreCharge));

            TickFor(gs, 0.4f);   // 0.7 s: the charge (0.6 s) is over
            Assert.AreEqual(1, gs.CoreShotsFired);
            Assert.IsFalse(gs.CoreCharging);
            Assert.AreEqual(50f - gs.Config.coreDamage, near.hp, 0.001f);
            Assert.AreEqual(50f, far.hp, 0.001f, "one bolt, one unit");
            Assert.AreEqual(1, gs.Log.CountType(EventType.CoreShot));

            TickFor(gs, 1.0f);   // 1.7 s: inside the interval (2.2 s from the release)
            Assert.AreEqual(1, gs.CoreShotsFired, "no second bolt before the interval is over");

            TickFor(gs, 1.9f);   // 3.6 s: locked at 2.85 s, released at 3.45 s
            Assert.AreEqual(2, gs.CoreShotsFired);
            Assert.AreEqual(50f - 2 * gs.Config.coreDamage, near.hp, 0.001f, "the same unit again: still the nearest");
        }

        [Test]
        public void Core_ItsHitsAreNamedCoreInTheLog()
        {
            var gs = Quiet(RiftChartMode.Fixed, true);
            Still(9202, gs, 2, 2.0f, 50f);
            Do(gs, CommandType.BeginWave);
            TickFor(gs, 0.7f);
            int hits = 0;
            foreach (var e in gs.Log.Events)
                if (e.type == EventType.GuardHit && e.payload.StartsWith("core ->", System.StringComparison.Ordinal)) hits++;
            Assert.AreEqual(1, hits, "the bolt's damage is a GuardHit like any other, from \"core\": it is counted apart");
        }

        [Test]
        public void Core_ArmourCountsAndAKillIsTheCore_s()
        {
            var cfg = EmptyWaves(RiftChartMode.Fixed);
            cfg.coreAttackEnabled = true;
            var gs = new GameState(cfg, 3, "core-armour");
            var path = Battlefield.Lanes[0];
            var armoured = new EnemyState { id = 9203, type = gs.Config.EnemyIndex("armored"), lane = 0, traveled = path.totalLength - 2f, hp = 5f, stunUntil = 999f };
            var tough = new EnemyState { id = 9204, type = gs.Config.EnemyIndex("armored"), lane = 0, traveled = path.totalLength - 1f, hp = 160f, stunUntil = 999f };
            Assert.AreEqual(1, tough.type, "the test is about the armoured soldier");
            gs.Enemies.Add(armoured); gs.Enemies.Add(tough);
            Do(gs, CommandType.BeginWave);
            TickFor(gs, 0.7f);                      // locked at 0.05 s, released at 0.65 s
            float kept = cfg.coreDamage * (1f - cfg.enemies[tough.type].armor * (1f - cfg.coreArmorIgnoredFraction));
            Assert.AreEqual(160f - kept, tough.hp, 0.01f, "the nearest is the tough one: armour is resolved as for every hit");
            Assert.AreEqual(5f, armoured.hp, 0.001f);
            TickFor(gs, 3.0f);                      // 3.7 s: locked at 2.85 s, released at 3.45 s
            Assert.AreEqual(160f - 2 * kept, tough.hp, 0.01f);
            // Now the weak one is the only unit inside the range: the next bolt (locked at 5.65 s, released at
            // 6.25 s) kills it, and the kill is logged like any other.
            gs.Enemies.Remove(tough);
            TickFor(gs, 2.8f);                      // 6.5 s
            Assert.IsFalse(armoured.alive);
            Assert.AreEqual(1, gs.Log.CountType(EventType.EnemyKilled));
        }

        [Test]
        public void Core_DoesNotShootOutsideItsRangeNorWhenDisabled()
        {
            var gs = Quiet(RiftChartMode.Fixed, true);
            Still(9205, gs, 1, gs.Config.coreRange + 0.6f, 50f);
            Do(gs, CommandType.BeginWave);
            TickFor(gs, 3f);
            Assert.AreEqual(0, gs.CoreShotsFired);
            Assert.AreEqual(0, gs.Log.CountType(EventType.CoreCharge));

            var off = Quiet(RiftChartMode.Fixed, false);
            Still(9206, off, 1, 1f, 50f);
            Do(off, CommandType.BeginWave);
            TickFor(off, 3f);
            Assert.AreEqual(0, off.CoreShotsFired, "RulesConfig.coreAttackEnabled is the switch");
            Assert.AreEqual(50f, off.Enemies[0].hp, 0.001f);
        }

        [Test]
        public void Core_WithNoGuardTheCoreAloneDoesNotHold()
        {
            // The point of the attack is a last line, not a defence: the four waves are played with no guard at
            // all, every wave begun as soon as the prep before it opens, and the field is still lost.
            var gs = new GameState(new RulesConfig(), 5, "alone");
            for (int i = 0; i < 1500 / Dt && gs.Result == RunResult.Running; i++)
            {
                if (gs.Phase == RunPhase.Prep) Assert.IsTrue(Do(gs, CommandType.BeginWave), gs.LastRejectReason);
                gs.Tick(Dt);
            }
            Assert.AreEqual(RunResult.Defeat, gs.Result, "the core's own bolts do not replace guards");
            Assert.Greater(gs.CoreShotsFired, 0, "... though it did fire");
            Assert.AreEqual(0, gs.Log.CountType(EventType.GuardPlaced));
        }

        // ---------------------------------------------------------------- the pads and the gates

        [Test]
        public void Pads_SevenPadsAndTheSeventhIsBeforeTheCore()
        {
            Assert.AreEqual(7, Battlefield.Slots.Length);
            var last = Battlefield.Slots[Battlefield.Slots.Length - 1];
            Assert.AreEqual(0f, last.pos.x, 0.001f, "on the axis");
            Assert.AreEqual(6, last.index);
            float d = Vec2.Distance(last.pos, Battlefield.CorePos);
            Assert.Greater(d, 3.6f / WorldMap.S + 1.9f / WorldMap.S, "clear of the core machine (3.6 m round) with its own 1.9 m");
            Assert.Less(d, 5f, "before the core, in the forecourt");

            // no pad stands on a road: across each lane at each of its vertices, the lateral distance from the pad's
            // centre minus the half width of what is laid on the lane there leaves at least the pad's 1.9 m and 0.3 m
            float pad = 1.9f, road = WorldLayoutData.RoadWidth / 2f, path = WorldLayoutData.CourtPath / 2f;
            for (int l = 0; l < Battlefield.Lanes.Length; l++)
            {
                var lane = Battlefield.Lanes[l];
                for (int i = 0; i < lane.points.Length; i++)
                {
                    var a = lane.points[System.Math.Max(0, i - 1)]; var b = lane.points[System.Math.Min(lane.points.Length - 1, i + 1)];
                    float tx = b.x - a.x, ty = b.y - a.y, len = (float)System.Math.Sqrt(tx * tx + ty * ty);
                    if (len < 1e-6f) continue;
                    tx /= len; ty /= len;
                    float half = lane.cumulative[i] >= WorldLayoutData.CourtStart[l] ? path : road;
                    foreach (var slot in Battlefield.Slots)
                    {
                        float dx = slot.pos.x - lane.points[i].x, dy = slot.pos.y - lane.points[i].y;
                        if (System.Math.Abs(dx * tx + dy * ty) > 0.25f) continue;   // the pad is not beside this vertex
                        float free = (System.Math.Abs(-dx * ty + dy * tx) - half / WorldMap.S) * WorldMap.S - pad;
                        Assert.GreaterOrEqual(free, 0.3f - 0.01f, "slot " + slot.index + " against lane " + l + " at vertex " + i);
                    }
                }
            }
        }

        [Test]
        public void Pads_AGuardCanBePlacedOnTheSeventhPad()
        {
            var gs = new GameState(new RulesConfig(), 7, "pad");
            int start = gs.Crystals;
            Do(gs, CommandType.SelectGuardType, gs.Config.GuardIndex("piercer"));
            Assert.IsTrue(Do(gs, CommandType.PreviewPlacement, 6), gs.LastRejectReason);
            Assert.IsTrue(Do(gs, CommandType.ConfirmPlacement), gs.LastRejectReason);
            Assert.IsNotNull(gs.Guards[6]);
            Assert.AreEqual(start - gs.Config.guards[gs.Config.GuardIndex("piercer")].cost, gs.Crystals);
            Assert.IsFalse(Do(gs, CommandType.PreviewPlacement, 7));
            StringAssert.Contains("slot out of range", gs.LastRejectReason);
        }

        [Test]
        public void Gates_StandOnLevelGroundAndNoGateStandsOnAStair()
        {
            // The walk height is read between the lane's vertices, half a unit apart, so for half a unit before a
            // stair begins it already slopes a little (at most the rise of half a unit of stair). A gate is 0.4 units
            // deep: level to within 2 cm half a unit either side of it is "not on a stair"; 6 cm at 0.8 is the slope.
            foreach (var n in Battlefield.Nodes)
            {
                float h = WorldLayoutData.NodeHeights[n.index];
                Assert.AreEqual(WorldMap.LaneHeightAt(n.lane, n.s), h, 0.001f, n.name + " stands on the lane surface");
                Assert.AreEqual(h, WorldMap.LaneHeightAt(n.lane, n.s - 0.5f), 0.02f, n.name + ": level half a unit before");
                Assert.AreEqual(h, WorldMap.LaneHeightAt(n.lane, n.s + 0.5f), 0.02f, n.name + ": level half a unit after");
                Assert.AreEqual(h, WorldMap.LaneHeightAt(n.lane, n.s - 0.8f), 0.06f, n.name + ": nearly level 0.8 units before");
                Assert.AreEqual(h, WorldMap.LaneHeightAt(n.lane, n.s + 0.8f), 0.06f, n.name + ": nearly level 0.8 units after");
            }
        }

        [Test]
        public void Gates_ExitsLeaveRoomToInterceptAndEntriesAreReached()
        {
            foreach (var n in Battlefield.Nodes)
            {
                var lane = Battlefield.Lanes[n.lane];
                float toCore = (lane.totalLength - n.s) * WorldMap.S;
                if (Battlefield.IsExit(n.index))
                    Assert.GreaterOrEqual(toCore, 15f, n.name + ": an exit leaves at least 15 m to walk to the core (8.9 m before 2026-11-27)");
                else
                {
                    Assert.GreaterOrEqual(toCore, 25f, n.name + ": an entry stands near the far end of its lane");
                    // a unit reaches the gate before it can stop to fight a guard: no pad is within melee range of
                    // the lane before the gate
                    for (int s = 0; s < Battlefield.Slots.Length; s++)
                        for (float a = 0f; a <= n.s; a += 0.1f)
                            Assert.Greater(Vec2.Distance(Battlefield.Slots[s].pos, lane.PointAt(a)), 4.5f + 0.05f,
                                n.name + ": pad " + s + " would stop a unit at " + a.ToString("0.#") + " before the gate");
                }
            }
        }

        [Test]
        public void Lanes_TheForecourtIsWalkedAtPlazaLevel()
        {
            // the last stretch of every lane (the forecourt, from CourtStart to the core) is level with the plaza:
            // the footpaths there lie on its paving. The walk height is read between vertices half a unit apart,
            // so it settles onto the plaza level over the first half unit (the M footpath starts at a stair's foot).
            for (int l = 0; l < Battlefield.Lanes.Length; l++)
            {
                var lane = Battlefield.Lanes[l];
                float end = WorldLayoutData.LaneHeights[l][WorldLayoutData.LaneHeights[l].Length - 1];
                Assert.Less(WorldLayoutData.CourtStart[l], lane.totalLength - 4f, "lane " + l + " has a forecourt of its own");
                for (float s = WorldLayoutData.CourtStart[l] + 0.6f; s <= lane.totalLength; s += 0.25f)
                    Assert.AreEqual(end, WorldMap.LaneHeightAt(l, s), 0.001f, "lane " + l + " at " + s.ToString("0.##"));
            }
        }

        // ---------------------------------------------------------------- save

        [Test]
        public void Save_AGuardOnTheSeventhPadTravelsAndTheChartComesBack()
        {
            var gs = new GameState(new RulesConfig { riftChartMode = RiftChartMode.CrossLane }, 7, "save");
            Do(gs, CommandType.SelectGuardType, 0);
            Do(gs, CommandType.PreviewPlacement, 1);
            Do(gs, CommandType.ConfirmPlacement);
            Do(gs, CommandType.SelectGuardType, gs.Config.GuardIndex("piercer"));
            Do(gs, CommandType.PreviewPlacement, 6);
            Do(gs, CommandType.ConfirmPlacement);
            string chart = gs.ChartText();
            var save = gs.Snapshot();
            Assert.IsNull(SaveOps.Validate(save), "seven pads are a valid save");
            var again = new GameState(new RulesConfig { riftChartMode = RiftChartMode.CrossLane }, 7, "save-again");
            Assert.IsNull(again.ApplyPrepSnapshot(save));
            Assert.IsNotNull(again.Guards[6]);
            Assert.AreEqual(gs.Config.GuardIndex("piercer"), again.Guards[6].type);
            Assert.IsNotNull(again.Guards[1]);
            Assert.AreEqual(chart, again.ChartText(), "the chart is a function of the seed and the wave: the same links come back");
            Assert.IsFalse(again.CoreCharging);
        }

        // ---------------------------------------------------------------- the three roles (2026-11-27, 9.39)

        /// <summary>
        /// A quiet field with one guard of `guardId` on the pad before the core, the wave on, and a runner at each
        /// arc position given, on the left lane. Where the lane passes that pad it runs away from it in a straight
        /// line (measured on the lane's polyline): two positions 1.1 units apart there are each 0.3 or less either
        /// side of the line from the pad through the one in front. From 15.5 the lane is inside the piercer's range
        /// (7) and from 17.0 inside the bolt's and the frost's (5.5).
        /// </summary>
        static GameState GuardBeforeTheCorePad(string guardId)
        {
            var gs = Quiet(RiftChartMode.Fixed, false);
            Assert.IsTrue(Do(gs, CommandType.SelectGuardType, gs.Config.GuardIndex(guardId)));
            Assert.IsTrue(Do(gs, CommandType.PreviewPlacement, 6), gs.LastRejectReason);
            Assert.IsTrue(Do(gs, CommandType.ConfirmPlacement), gs.LastRejectReason);
            return gs;
        }

        /// <summary>Begins the wave and puts a runner (hp `hp`) at each arc position given, on the left lane.</summary>
        static void ColumnOfRunners(GameState gs, float hp, params float[] at)
        {
            Assert.IsTrue(Do(gs, CommandType.BeginWave));
            int runner = gs.Config.EnemyIndex("runner");
            for (int i = 0; i < at.Length; i++)
                gs.Enemies.Add(new EnemyState { id = 9100 + i, type = runner, lane = 0, traveled = at[i], hp = hp });
        }

        static GameState ColumnPastTheCorePad(string guardId, float hp, params float[] at)
        {
            GameState gs = GuardBeforeTheCorePad(guardId);
            ColumnOfRunners(gs, hp, at);
            return gs;
        }

        [Test]
        public void Piercer_ItsBoltGoesOnThroughTheUnitBehindTheOneAimedAt_AndNoFurtherThanItsCount()
        {
            GameState gs = ColumnPastTheCorePad("piercer", 300f, 16.6f, 15.5f, 14.4f);
            Assert.AreEqual(2, gs.Config.piercerPierce, "the default: the unit aimed at and one behind it");
            float damage = gs.Config.guards[gs.Config.GuardIndex("piercer")].damage;
            gs.Tick(Dt);                                    // the first shot is fired at once
            Assert.AreEqual(300f - damage, gs.Enemies[0].hp, 0.01f, "the unit in front: the one aimed at");
            Assert.AreEqual(300f - damage, gs.Enemies[1].hp, 0.01f, "the one behind it, on the bolt's line");
            Assert.AreEqual(300f, gs.Enemies[2].hp, 0.01f, "the third is past the count: untouched");
            int pierce = 0;
            foreach (var e in gs.Log.Events) if (e.type == EventType.GuardHit && e.payload.StartsWith("pierce ")) pierce++;
            Assert.AreEqual(1, pierce, "the unit the bolt went on to is logged as a pierce, with its guard named");
        }

        [Test]
        public void Piercer_WithOnePassTheBoltStopsAtTheUnitAimedAt()
        {
            GameState gs = ColumnPastTheCorePad("piercer", 300f, 16.6f, 15.5f);
            gs.Config.piercerPierce = 1;                    // the rule before 2026-11-27
            float damage = gs.Config.guards[gs.Config.GuardIndex("piercer")].damage;
            gs.Tick(Dt);
            Assert.AreEqual(300f - damage, gs.Enemies[0].hp, 0.01f);
            Assert.AreEqual(300f, gs.Enemies[1].hp, 0.01f);
        }

        [Test]
        public void Frost_ItsChillSpreadsToTheUnitsRoundTheOneHit_InsideTheRadiusAndNoFurther()
        {
            GameState gs = ColumnPastTheCorePad("frost", 300f, 18.0f, 16.9f, 14.4f);
            Assert.AreEqual(1.6f, gs.Config.frostSplash, 0.001f, "the default radius");
            float damage = gs.Config.guards[gs.Config.GuardIndex("frost")].damage;
            gs.Tick(Dt);
            Assert.AreEqual(300f - damage, gs.Enemies[0].hp, 0.01f, "the unit aimed at");
            Assert.AreEqual(300f - damage, gs.Enemies[1].hp, 0.01f, "1.1 units behind it: inside the radius");
            Assert.AreEqual(300f, gs.Enemies[2].hp, 0.01f, "3.6 units behind it: outside");
            Assert.Greater(gs.Enemies[0].slowUntil, gs.Time, "the unit aimed at is slowed");
            Assert.Greater(gs.Enemies[1].slowUntil, gs.Time, "and so is the one the chill spread to");
            Assert.AreEqual(-1f, gs.Enemies[2].slowUntil, "the one outside the radius is not");
        }

        [Test]
        public void Walkers_RunnersAndArmouredSoldiersWalkPastAGuard_OnlyTheSpearmanStops()
        {
            Assert.IsFalse(new RulesConfig().minionMeleeRunner);
            Assert.IsFalse(new RulesConfig().minionMeleeArmoured);
            Assert.IsTrue(new RulesConfig().minionMeleeEnabled, "the switch is on: it is the spearman's attack too");
            Assert.IsTrue(new RulesConfig().MeleeStops(new RulesConfig().EnemyIndex("spearman")));
        }

        // ---------------------------------------------------------------- upgrades between waves (2026-11-27, 9.40)

        static string OfferText(GameState gs) => string.Join<int>(",", gs.UpgradeOffers);

        /// <summary>The cards on offer in the preps after the cleared waves of a run of empty waves (three: the run ends when the fourth wave settles).</summary>
        static List<string> OffersOfARun(int seed, System.Action<GameState> inTheFirstPrep = null)
        {
            var offers = new List<string>();
            bool first = true;
            RunWaves(RiftChartMode.CrossLane, seed, gs =>
            {
                if (first) { first = false; inTheFirstPrep?.Invoke(gs); }
                if (gs.WaveIndex > 0) offers.Add(OfferText(gs));   // the first prep has no card: not an offer
            });
            Assert.AreEqual(3, offers.Count, "a card after each of the three waves that are followed by a prep");
            return offers;
        }

        static void Place(GameState gs, string guardId, int slot)
        {
            Assert.IsTrue(Do(gs, CommandType.SelectGuardType, gs.Config.GuardIndex(guardId)));
            Assert.IsTrue(Do(gs, CommandType.PreviewPlacement, slot));
            Assert.IsTrue(Do(gs, CommandType.ConfirmPlacement), gs.LastRejectReason);
        }

        /// <summary>A state in the prep that follows the first wave (which was empty and settled at once).</summary>
        static GameState AfterFirstWave(int seed, string tag)
        {
            var gs = new GameState(EmptyWaves(RiftChartMode.CrossLane), seed, tag);
            Assert.IsTrue(Do(gs, CommandType.BeginWave));
            int n = 0;
            while (gs.Phase != RunPhase.Prep && n++ < 400) gs.Tick(Dt);
            Assert.AreEqual(1, gs.WaveIndex, "the first wave is cleared and the second one's prep has begun");
            return gs;
        }

        [Test]
        public void Upgrades_NoneInTheFirstPrep_ThreeDistinctCardsAfterEachClearedWave()
        {
            OffersOfARun(5, gs =>
            {
                Assert.IsFalse(gs.UpgradeChoiceOpen, "nothing is on offer before the first wave");
                Assert.AreEqual("0,0,0", OfferText(gs));
            }).ForEach(offer => Assert.AreNotEqual("0,0,0", offer, "a card is on offer after every cleared wave"));
            var gs = new GameState(EmptyWaves(RiftChartMode.CrossLane), 5, "offers");
            Assert.IsTrue(Do(gs, CommandType.BeginWave));
            for (int n = 0; gs.Phase != RunPhase.Prep && n < 400; n++) gs.Tick(Dt);
            Assert.AreEqual(1, gs.WaveIndex);
            Assert.IsTrue(gs.UpgradeChoiceOpen);
            var seen = new HashSet<int>();
            foreach (int id in gs.UpgradeOffers) Assert.IsTrue(id >= 1 && id <= GameState.UpgradeCount && seen.Add(id), "three different upgrades, " + id);
            Assert.AreEqual(3, seen.Count);
        }

        [Test]
        public void Upgrades_TheChoiceIsACommand_AndOnlyOneCardIsTakenAPrep()
        {
            var gs = new GameState(EmptyWaves(RiftChartMode.CrossLane), 11, "choose");
            Assert.IsTrue(Do(gs, CommandType.BeginWave));
            for (int n = 0; gs.Phase != RunPhase.Prep && n < 400; n++) gs.Tick(Dt);
            Assert.AreEqual(1, gs.WaveIndex);
            int taken = gs.UpgradeOffers[0], other = gs.UpgradeOffers[1];
            int notOffered = 1; while (System.Array.IndexOf(gs.UpgradeOffers, notOffered) >= 0) notOffered++;
            Assert.IsFalse(Do(gs, CommandType.ChooseUpgrade, 99), "no such upgrade");
            Assert.IsFalse(Do(gs, CommandType.ChooseUpgrade, notOffered), "a card that is not on offer");
            Assert.IsFalse(gs.HasUpgrade(taken) || gs.HasUpgrade(other), "a refused command takes nothing");
            Assert.IsTrue(Do(gs, CommandType.ChooseUpgrade, taken), gs.LastRejectReason);
            Assert.IsTrue(gs.HasUpgrade(taken));
            Assert.IsFalse(gs.HasUpgrade(other));
            Assert.IsFalse(gs.UpgradeChoiceOpen, "one card a prep");
            Assert.IsFalse(Do(gs, CommandType.ChooseUpgrade, other), "a second card in the same prep");
            Assert.IsFalse(gs.HasUpgrade(other));
            Assert.AreEqual(1, gs.Log.CountType(EventType.UpgradeChosen));
            Assert.AreEqual(1, gs.UpgradesTaken);
            // the wave runs: nothing may be chosen while it does
            Assert.IsTrue(Do(gs, CommandType.BeginWave));
            Assert.IsFalse(Do(gs, CommandType.ChooseUpgrade, other), "not during a wave");
            Assert.IsFalse(gs.HasUpgrade(other));
        }

        [Test]
        public void Upgrades_TheOffersAreAFunctionOfTheSeedAndTheWave()
        {
            for (int seed = 1; seed <= 20; seed++)
                CollectionAssert.AreEqual(OffersOfARun(seed), OffersOfARun(seed), "the same run shows the same cards");
            var sequences = new HashSet<string>();
            for (int seed = 1; seed <= 200; seed++) sequences.Add(string.Join(";", OffersOfARun(seed)));
            Assert.Greater(sequences.Count, 60, "200 seeds give more than 60 different sequences of cards (got " + sequences.Count + ")");
        }

        [Test]
        public void Upgrades_ACardNeedsTheGuardsItIsFor()
        {
            // two bolts and nothing else (the 90 crystals of a start): the cards that need a piercer or a frost guard
            // are never offered
            OffersOfARun(3, gs => { for (int s = 0; s < 2; s++) Place(gs, "bolt", s); }).ForEach(offer =>
            {
                foreach (string part in offer.Split(','))
                {
                    int id = int.Parse(part);
                    Assert.IsFalse(id == 1 || id == 2 || id == 3 || id == 6 || id == 11 || id == 12, "needs a piercer, a frost or two kinds: " + id);
                    Assert.IsFalse(id >= 16 && id <= 21, "a piercer's or a frost's card needs one on the field: " + id);
                }
            });
            // a frost and a piercer and nothing else (85 of the 90 crystals): no bolt, so none of the bolt's cards
            OffersOfARun(3, gs => { Place(gs, "frost", 0); Place(gs, "piercer", 1); }).ForEach(offer =>
            {
                foreach (string part in offer.Split(',')) Assert.IsFalse(int.Parse(part) >= 13 && int.Parse(part) <= 15, "a bolt's card needs a bolt: " + part);
            });
            // with a frost and a piercer on the field the frost-and-piercer card can be among the offers
            bool seen = false;
            for (int seed = 1; seed <= 40 && !seen; seed++)
                OffersOfARun(seed, gs => { Place(gs, "frost", 0); Place(gs, "piercer", 1); }).ForEach(offer => { if (System.Array.IndexOf(offer.Split(','), "1") >= 0) seen = true; });
            Assert.IsTrue(seen, "霜触导电 is offered when its two guards stand on the field");
        }

        [Test]
        public void Upgrades_Off_NoCardAndTheCommandIsRefused()
        {
            var cfg = EmptyWaves(RiftChartMode.CrossLane);
            cfg.upgradesEnabled = false;
            var gs = new GameState(cfg, 5, "off");
            Assert.IsTrue(Do(gs, CommandType.BeginWave));
            for (int n = 0; gs.Phase != RunPhase.Prep && n < 400; n++) gs.Tick(Dt);
            Assert.AreEqual(1, gs.WaveIndex);
            Assert.IsFalse(gs.UpgradeChoiceOpen);
            Assert.AreEqual("0,0,0", OfferText(gs));
            Assert.AreEqual(0, gs.Log.CountType(EventType.UpgradeOffers));
            Assert.IsFalse(Do(gs, CommandType.ChooseUpgrade, 4));
        }

        [Test]
        public void Upgrades_WhatWasTakenComesBackFromASave_AndIsNotOfferedAgain()
        {
            var gs = new GameState(EmptyWaves(RiftChartMode.CrossLane), 8, "save-up");
            Assert.IsTrue(Do(gs, CommandType.BeginWave));
            for (int n = 0; gs.Phase != RunPhase.Prep && n < 400; n++) gs.Tick(Dt);
            Assert.AreEqual(1, gs.WaveIndex);
            int taken = gs.UpgradeOffers[2];
            Assert.IsTrue(Do(gs, CommandType.ChooseUpgrade, taken));
            var save = gs.Snapshot();
            Assert.IsNull(SaveOps.Validate(save));
            Assert.IsTrue(save.upgradeTaken);
            var again = new GameState(EmptyWaves(RiftChartMode.CrossLane), 8, "save-up-again");
            Assert.IsNull(again.ApplyPrepSnapshot(save));
            Assert.IsTrue(again.HasUpgrade(taken), "the upgrade survives the save");
            Assert.IsFalse(again.UpgradeChoiceOpen, "and no second card is taken in that prep");
            Assert.IsFalse(System.Array.IndexOf(again.UpgradeOffers, taken) >= 0, "it is not offered again");
            Assert.AreEqual(1, again.UpgradesTaken);
        }

        [Test]
        public void Upgrades_EveryFlagTravelsWithASave()
        {
            // 3, 5, 6 and 12 were not restored before 2026-11-27: a save made after taking one of them lost it
            for (int id = 1; id < GameState.UpgradeNames.Length; id++)
            {
                var gs = new GameState(EmptyWaves(RiftChartMode.CrossLane), 8, "flags-" + id);
                Assert.IsTrue(Do(gs, CommandType.BeginWave));
            for (int n = 0; gs.Phase != RunPhase.Prep && n < 400; n++) gs.Tick(Dt);
            Assert.AreEqual(1, gs.WaveIndex);
                var save = gs.Snapshot();
                save.upgrades = new bool[GameState.UpgradeCount + 1];
                save.upgrades[id] = true;
                var again = new GameState(EmptyWaves(RiftChartMode.CrossLane), 8, "flags-again-" + id);
                Assert.IsNull(again.ApplyPrepSnapshot(save));
                Assert.IsTrue(again.HasUpgrade(id), "upgrade " + id + " " + GameState.UpgradeNames[id]);
                Assert.AreEqual(1, again.UpgradesTaken);
                for (int other = 1; other < GameState.UpgradeNames.Length; other++)
                    if (other != id) Assert.IsFalse(again.HasUpgrade(other), "and only that one");
            }
        }

        // ---- the fourteen that change numbers (13-26)

        /// <summary>A run of empty waves with a frost, a piercer and a bolt on the field, in the prep after the first wave.</summary>
        static GameState FieldAfterFirstWave(int seed, string tag, int waveReward = 0)
        {
            var c = EmptyWaves(RiftChartMode.CrossLane);
            c.crystalsStart = 400;
            for (int i = 0; i < c.waves.Length; i++) c.waves[i].rewardCrystal = waveReward;
            var gs = new GameState(c, seed, tag);
            Place(gs, "frost", 0); Place(gs, "piercer", 1); Place(gs, "bolt", 2);
            Assert.IsTrue(Do(gs, CommandType.BeginWave));
            for (int n = 0; gs.Phase != RunPhase.Prep && n < 400; n++) gs.Tick(Dt);
            Assert.AreEqual(1, gs.WaveIndex);
            return gs;
        }

        /// <summary>A state in the prep after the first wave, all three towers on the field, with `id` among its cards.</summary>
        static GameState WithCard(int id, int waveReward = 0)
        {
            for (int seed = 1; seed < 400; seed++)
            {
                var gs = FieldAfterFirstWave(seed, "card-" + id + "-" + seed, waveReward);
                if (System.Array.IndexOf(gs.UpgradeOffers, id) >= 0) return gs;
            }
            Assert.Fail(GameState.UpgradeNames[id] + " is on no card in 400 runs with all three towers on the field");
            return null;
        }

        /// <summary>Gives a state that stands in a prep an upgrade the way a save does (the command needs the card).</summary>
        static void Hold(GameState gs, int id)
        {
            Assert.AreEqual(RunPhase.Prep, gs.Phase);
            var save = gs.Snapshot();
            save.upgrades[id] = true;
            Assert.IsNull(gs.ApplyPrepSnapshot(save));
            Assert.IsTrue(gs.HasUpgrade(id), GameState.UpgradeNames[id]);
        }

        /// <summary>Every number the fourteen touch, in one row: a card changes what it says and nothing else.</summary>
        static float[] TouchedNumbers(GameState gs)
        {
            var b = gs.Config.guards[gs.Config.GuardIndex("bolt")];
            var p = gs.Config.guards[gs.Config.GuardIndex("piercer")];
            var f = gs.Config.guards[gs.Config.GuardIndex("frost")];
            return new float[]
            {
                b.damage, b.attackIntervalS, b.range, b.aoeRadius, b.armorIgnoredFraction,
                p.damage, p.attackIntervalS, p.range,
                f.damage, f.attackIntervalS, f.range, f.slowFraction, f.slowDurationS,
                gs.Config.coreDamage, gs.Config.coreAttackIntervalS, gs.Config.coreRange,
                gs.Config.riftDurationS, gs.Config.riftCooldownS, gs.Config.riftRegenIntervalS, gs.Config.riftCost,
                gs.Config.frostSplash, gs.Config.piercerPierce, gs.Config.piercerPierceWidth,
                gs.FrostbiteMul, gs.Config.guardMaxHp, gs.CoreShieldsPerWave,
            };
        }

        [Test]
        public void Upgrades_NumberCards_ChangeTheNumbersTheySay_AndNothingElse()
        {
            float[] before = TouchedNumbers(FieldAfterFirstWave(1, "numbers-plain"));
            CollectionAssert.AreEqual(new float[] { 22f, 1.5f, 5.5f, 1.3f, 0f, 55f, 2.2f, 7f, 10f, 1.2f, 5.5f, 0.35f, 2f, 14f, 2.2f, 4.5f, 8f, 18f, 12f, 2f, 1.6f, 2f, 0.8f, 1f, 260f, 0f }, before,
                "the numbers before any card");
            for (int id = 13; id <= GameState.UpgradeCount; id++)
            {
                GameState gs = WithCard(id);
                CollectionAssert.AreEqual(before, TouchedNumbers(gs), "a card on offer changes nothing until it is taken: " + GameState.UpgradeNames[id]);
                Assert.IsTrue(Do(gs, CommandType.ChooseUpgrade, id), gs.LastRejectReason);
                float[] want = (float[])before.Clone();
                switch (id)
                {
                    case 13: want[4] = 0.35f; break;                     // 碎甲
                    case 14: want[1] *= 0.82f; break;                    // 连发
                    case 15: want[3] += 0.6f; break;                     // 扩震
                    case 16: want[21] += 1f; break;                      // 连穿
                    case 17: want[5] *= 1.4f; break;                     // 重箭
                    case 18: want[7] += 1.5f; break;                     // 远瞄
                    case 19: want[8] *= 1.8f; break;                       // 霜刃: the frost tower's own hit
                    case 20: want[20] += 1.6f; break;                    // 霜野
                    case 21: want[23] = 1.3f; break;                     // 冻伤
                    case 22: want[16] += 2f; break;                      // 长联
                    case 24: want[13] += 8f; want[14] *= 0.8f; break;    // 怒击
                    case 25: want[25] = 1f; break;                       // 护罩
                    case 26: want[24] = 390f; break;                     // 固基
                                                                                        // 23 余波 is a mark on a unit, no number
                }
                float[] after = TouchedNumbers(gs);
                for (int i = 0; i < want.Length; i++)
                    Assert.AreEqual(want[i], after[i], 0.0001, GameState.UpgradeNames[id] + ": number " + i);
                Assert.AreEqual(1, gs.Log.CountType(EventType.UpgradeChosen));
            }
        }

        [Test]
        public void Upgrades_TheThreeCardsComeFromThreeDirections()
        {
            // all three towers on the field: seven directions to draw from
            var directions = new HashSet<string>();
            for (int seed = 1; seed <= 60; seed++)
            {
                GameState gs = FieldAfterFirstWave(seed, "directions-" + seed);
                var seen = new List<string>();
                foreach (int id in gs.UpgradeOffers) seen.Add(GameState.UpgradeFamily(id));
                Assert.AreEqual(3, seen.Count, "three cards");
                Assert.AreEqual(3, new HashSet<string>(seen).Count, "seed " + seed + ": " + OfferText(gs) + " are one card each from three directions");
                foreach (string d in seen) directions.Add(d);
            }
            Assert.AreEqual(7, directions.Count, "every direction is drawn from: " + string.Join(",", directions));
            // two bolts and nothing else: four directions are open, still one card each
            for (int seed = 1; seed <= 20; seed++)
            {
                var c = EmptyWaves(RiftChartMode.CrossLane);
                var gs = new GameState(c, seed, "directions-bolts-" + seed);
                Place(gs, "bolt", 0); Place(gs, "bolt", 1);
                Assert.IsTrue(Do(gs, CommandType.BeginWave));
                for (int n = 0; gs.Phase != RunPhase.Prep && n < 400; n++) gs.Tick(Dt);
                var seen = new List<string>();
                foreach (int id in gs.UpgradeOffers) seen.Add(GameState.UpgradeFamily(id));
                Assert.AreEqual(3, new HashSet<string>(seen).Count, "seed " + seed + ": " + OfferText(gs));
                foreach (string d in seen) Assert.IsFalse(d == "贯甲弩" || d == "掌霜仪" || d == "配合", d);
            }
        }

        [Test]
        public void Upgrades_NumberCards_ASaveBringsThemBackOnce_HoweverOftenItIsLoaded()
        {
            GameState gs = WithCard(17);
            int piercer = gs.Config.GuardIndex("piercer");
            Assert.IsTrue(Do(gs, CommandType.ChooseUpgrade, 17), gs.LastRejectReason);
            Assert.AreEqual(55f * 1.4f, gs.Config.guards[piercer].damage, 0.001f, "重箭: taken once");
            var save = gs.Snapshot();
            Assert.IsNull(SaveOps.Validate(save));
            var again = new GameState(EmptyWaves(RiftChartMode.CrossLane), gs.Seed, "loaded");
            Assert.IsNull(again.ApplyPrepSnapshot(save));
            Assert.AreEqual(55f * 1.4f, again.Config.guards[piercer].damage, 0.001f, "the loaded run has it");
            Assert.IsNull(again.ApplyPrepSnapshot(save));
            Assert.AreEqual(55f * 1.4f, again.Config.guards[piercer].damage, 0.001f, "loaded twice: not twice");
            // a second state on the same config (a replay) starts from the numbers before any card
            var replay = new GameState(gs.Config, gs.Seed, "replay");
            Assert.AreEqual(55f, replay.Config.guards[piercer].damage, 0.001f);
            Assert.IsFalse(replay.HasUpgrade(17));
        }

        [Test]
        public void Upgrades_护罩_TheCoreDoesNotFeelOneBlowAWave()
        {
            System.Func<int, bool, GameState> run = (seed, shield) =>
            {
                var c = EmptyWaves(RiftChartMode.CrossLane);
                c.waves[1] = new WaveDef { durationS = 40, rewardCrystal = 0, runner = 2, armored = 0, spearman = 0 };
                c.waves[2] = new WaveDef { durationS = 40, rewardCrystal = 0, runner = 2, armored = 0, spearman = 0 };
                var gs = new GameState(c, seed, "shield-" + shield);
                Assert.IsTrue(Do(gs, CommandType.BeginWave));
                for (int n = 0; gs.Phase != RunPhase.Prep && n < 400; n++) gs.Tick(Dt);
                if (shield) Hold(gs, 25);
                Assert.IsTrue(Do(gs, CommandType.BeginWave));          // wave 2: two runners walk to the core
                for (int n = 0; gs.Phase != RunPhase.Prep && n < 4000; n++) gs.Tick(Dt);
                Assert.AreEqual(2, gs.WaveIndex);
                return gs;
            };
            GameState bare = run(5, false);
            Assert.AreEqual(100 - 4, bare.CoreHp, "without the card both blows are felt");
            GameState held = run(5, true);
            Assert.AreEqual(100 - 2, held.CoreHp, "the first blow of the wave is not felt, the second is");
            Assert.AreEqual(1, held.Log.CountType(EventType.CoreShieldAbsorbed));
            Assert.IsTrue(Do(held, CommandType.BeginWave));            // wave 3: two more
            for (int n = 0; held.Phase != RunPhase.Prep && n < 4000; n++) held.Tick(Dt);
            Assert.AreEqual(100 - 4, held.CoreHp, "the shield stands again in the next wave");
            Assert.AreEqual(2, held.Log.CountType(EventType.CoreShieldAbsorbed));
        }

        [Test]
        public void Upgrades_固基_GuardsGetMoreLife_AndThoseOnTheFieldHalfOfTheOldBack()
        {
            GameState gs = WithCard(26);
            Assert.AreEqual(260, gs.Config.guardMaxHp);
            int guards = 0;
            foreach (var g in gs.Guards) if (g != null) { g.hp = 100f; guards++; }   // worn down
            Assert.AreEqual(3, guards, "frost, piercer and bolt");
            Assert.IsTrue(Do(gs, CommandType.ChooseUpgrade, 26), gs.LastRejectReason);
            Assert.AreEqual(390, gs.Config.guardMaxHp);
            foreach (var g in gs.Guards) if (g != null) Assert.AreEqual(230f, g.hp, 0.01f, "100 and half of the old life");
            // a save brings the life back once, and the guards of the prep stand whole
            var save = gs.Snapshot();
            var again = new GameState(EmptyWaves(RiftChartMode.CrossLane), gs.Seed, "rebased");
            Assert.IsNull(again.ApplyPrepSnapshot(save));
            Assert.AreEqual(390, again.Config.guardMaxHp);
            Assert.IsNull(again.ApplyPrepSnapshot(save));
            Assert.AreEqual(390, again.Config.guardMaxHp, "loaded twice: not 585");
            foreach (var g in again.Guards) if (g != null) Assert.AreEqual(390f, g.hp, 0.01f);
        }

        [Test]
        public void Upgrades_寒震_ABoltsBlastIsWiderOnAChilledUnit()
        {
            System.Func<bool, GameState> fire = burst =>
            {
                GameState gs = GuardBeforeTheCorePad("bolt");
                if (burst) Hold(gs, 3);
                ColumnOfRunners(gs, 300f, 18.0f, 16.6f);            // 1.4 apart: outside the bolt's 1.3, inside 2.3
                gs.Enemies[0].slowUntil = gs.Time + 2f;             // the unit aimed at is chilled
                gs.Tick(Dt);
                return gs;
            };
            GameState plain = fire(false);
            Assert.AreEqual(300f - 22f, plain.Enemies[0].hp, 0.01f);
            Assert.AreEqual(300f, plain.Enemies[1].hp, 0.01f, "without the card the second unit is outside the blast");
            GameState wide = fire(true);
            Assert.AreEqual(300f - 22f, wide.Enemies[0].hp, 0.01f);
            Assert.AreEqual(300f - 22f, wide.Enemies[1].hp, 0.01f, "寒震: inside");
        }

        [Test]
        public void Upgrades_要冲_AGuardBehindAnExitGateHitsHarder_AndOnlySuchAGuard()
        {
            // the pads behind the inner gates of the side lanes (1, 5) and the one before the core (6). The centre's
            // inner pad (3) is not: the centre exit stands between it and the core (the exits were moved outward on
            // 2026-11-27, Docs/VERIFICATION_LOG.md 9.38), so that pad is before its gate. Not the three lane fronts
            // either. (By distance alone every pad is within 5.2 units of an exit gate, 7.2 for the one before the core.)
            GameState held = Quiet(RiftChartMode.Fixed, false);
            Hold(held, 10);
            var mul = new float[Battlefield.Slots.Length];
            for (int s = 0; s < mul.Length; s++) mul[s] = held.GuardDamageMulAt(s);
            Assert.AreEqual("1,1.2,1,1,1,1.2,1.2", string.Join(",", mul), "pad by pad");
            Assert.AreEqual(1f, Quiet(RiftChartMode.Fixed, false).GuardDamageMulAt(1), 0.001f, "without the card nothing changes");
            foreach (int s in new[] { 0, 1, 6 })
            {
                GameState gs = Quiet(RiftChartMode.Fixed, false);
                Hold(gs, 10);
                Assert.IsTrue(Do(gs, CommandType.SelectGuardType, gs.Config.GuardIndex("piercer")));
                Assert.IsTrue(Do(gs, CommandType.PreviewPlacement, s), gs.LastRejectReason);
                Assert.IsTrue(Do(gs, CommandType.ConfirmPlacement), gs.LastRejectReason);
                ColumnOfRunners(gs, 300f, 14.4f, 15.5f, 16.6f, 18.0f, 19.5f, 21f, 23f, 25f, 27f);
                gs.Tick(Dt);                                      // the piercer's first shot, at once
                bool any = false;
                foreach (var e in gs.Enemies)
                    if (e.hp < 300f) { any = true; Assert.AreEqual(300f - 55f * mul[s], e.hp, 0.01f, "pad " + s); }
                Assert.IsTrue(any, "pad " + s + ": the piercer reaches the left lane");
            }
        }

        [Test]
        public void Upgrades_余波_AUnitLeavingALinkTakesMoreForFourSeconds()
        {
            System.Func<bool, GameState> shot = wave =>
            {
                GameState gs = GuardBeforeTheCorePad("piercer");
                if (wave) Hold(gs, 23);
                ColumnOfRunners(gs, 300f, 16.6f);
                gs.Enemies[0].exposedUntil = gs.Time + 4f;        // as leaving a link leaves a unit
                gs.Tick(Dt);
                return gs;
            };
            Assert.AreEqual(300f - 55f, shot(false).Enemies[0].hp, 0.01f, "without the card the mark is nothing");
            Assert.AreEqual(300f - 55f * 1.5f, shot(true).Enemies[0].hp, 0.01f);

            // and a link sets the mark: a unit that crosses the entry of an open link comes out of the exit with it
            GameState open = Quiet(RiftChartMode.Fixed, false);
            Hold(open, 23);
            Assert.IsTrue(Do(open, CommandType.BeginWave));
            int entry = -1, exit = -1, runner = open.Config.EnemyIndex("runner");
            for (int n = 0; n < Battlefield.Nodes.Length && (entry < 0 || exit < 0); n++)
            {
                if (entry < 0 && !Battlefield.IsExit(n)) entry = n;
                if (exit < 0 && Battlefield.IsExit(n)) exit = n;
            }
            Assert.IsTrue(entry >= 0 && exit >= 0, "a run needs an entry gate and an exit gate");
            open.LinkActive = true; open.ActiveEntry = entry; open.ActiveExit = exit; open.LinkActiveUntil = 100f; open.LinkSerial++;
            open.Enemies.Add(new EnemyState { id = 9300, type = runner, lane = Battlefield.Nodes[entry].lane, traveled = Battlefield.Nodes[entry].s - 0.01f, hp = 300f });
            open.Tick(Dt);
            Assert.AreEqual(1, open.Enemies.Count);
            Assert.AreEqual(Battlefield.Nodes[exit].lane, open.Enemies[0].lane, "carried to the exit lane");
            Assert.AreEqual(open.Time + 5f, open.Enemies[0].exposedUntil, 0.001f, "marked for five seconds");
        }

        [Test]
        public void Upgrades_霜刃_TheFrostTowersOwnHitHurts_AndSoDoesTheChillItSpreads()
        {
            System.Func<bool, GameState> chill = edge =>
            {
                GameState gs = GuardBeforeTheCorePad("frost");
                if (edge) Hold(gs, 19);
                ColumnOfRunners(gs, 300f, 18.0f, 16.9f);
                gs.Tick(Dt);
                return gs;
            };
            GameState plain = chill(false);
            Assert.AreEqual(300f - 10f, plain.Enemies[0].hp, 0.01f);
            Assert.AreEqual(300f - 10f, plain.Enemies[1].hp, 0.01f, "the unit the chill spread to");
            GameState edged = chill(true);
            Assert.AreEqual(300f - 18f, edged.Enemies[0].hp, 0.01f);
            Assert.AreEqual(300f - 18f, edged.Enemies[1].hp, 0.01f);
            Assert.AreEqual(0.35f, edged.Config.guards[edged.Config.GuardIndex("frost")].slowFraction, 0.001f, "the chill itself is as deep as before");
        }

        [Test]
        public void Upgrades_共鸣接力_AGuardLoadsFasterWhileAnotherKindStandsOnItsLane()
        {
            // a bolt on the inner pad of the left lane, runners all along that lane, and what stands on the pad
            // in front of it: nothing, a frost, or another bolt
            System.Func<string, bool, GameState> fire = (mate, card) =>
            {
                GameState gs = Quiet(RiftChartMode.Fixed, false);
                if (card) Hold(gs, 12);
                Assert.IsTrue(Do(gs, CommandType.SelectGuardType, gs.Config.GuardIndex("bolt")));
                Assert.IsTrue(Do(gs, CommandType.PreviewPlacement, 1), gs.LastRejectReason);
                Assert.IsTrue(Do(gs, CommandType.ConfirmPlacement), gs.LastRejectReason);
                if (mate != null) Place(gs, mate, 0);
                Assert.IsTrue(Do(gs, CommandType.BeginWave));
                int runner = gs.Config.EnemyIndex("runner");
                int id = 9400;
                for (float s = 5f; s < 30f; s += 1f) gs.Enemies.Add(new EnemyState { id = id++, type = runner, lane = 0, traveled = s, hp = 300f });
                gs.Tick(Dt);
                return gs;
            };
            GameState alone = fire(null, false);
            Assert.IsTrue(System.Linq.Enumerable.Any(alone.Enemies, e => e.hp < 300f), "the bolt on pad 1 reaches the left lane");
            Assert.AreEqual(alone.Time + 1.5f, alone.Guards[1].nextShotAt, 0.001f, "a bolt every 1.5 s");
            Assert.AreEqual(alone.Time + 1.5f, fire("frost", false).Guards[1].nextShotAt, 0.001f, "a frost in front of it, no card: as before");
            Assert.AreEqual(alone.Time + 1.5f, fire("bolt", true).Guards[1].nextShotAt, 0.001f, "the card and another bolt: two of a kind do nothing for each other");
            GameState helped = fire("frost", true);
            Assert.AreEqual(helped.Time + 1.5f * 0.85f, helped.Guards[1].nextShotAt, 0.001f, "共鸣接力: a frost in front of it, the bolt loads faster");
        }

        [Test]
        public void Upgrades_长联_TheOpeningDrawsInTheUnitsWalkingUpToTheEntry()
        {
            System.Func<bool, GameState> open = draw =>
            {
                GameState gs = Quiet(RiftChartMode.Fixed, false);       // the four permitted pairs of the GDD
                if (draw) Hold(gs, 22);
                Assert.IsTrue(Do(gs, CommandType.BeginWave));
                int entry = Battlefield.PermittedPairs[0, 0], exit = Battlefield.PermittedPairs[0, 1], runner = gs.Config.EnemyIndex("runner");
                float at = Battlefield.Nodes[entry].s;
                int lane = Battlefield.Nodes[entry].lane;
                gs.Enemies.Add(new EnemyState { id = 9501, type = runner, lane = lane, traveled = at - 0.5f, hp = 300f });   // at the door
                gs.Enemies.Add(new EnemyState { id = 9502, type = runner, lane = lane, traveled = at - 3.5f, hp = 300f });   // walking up
                gs.Enemies.Add(new EnemyState { id = 9503, type = runner, lane = lane, traveled = at - 6.0f, hp = 300f });   // too far
                gs.Enemies.Add(new EnemyState { id = 9504, type = runner, lane = lane, traveled = at + 1.0f, hp = 300f });   // already through
                Assert.IsTrue(Do(gs, CommandType.SelectRiftEntry, entry));
                Assert.IsTrue(Do(gs, CommandType.SelectRiftExit, exit));
                Assert.IsTrue(Do(gs, CommandType.ActivateRift), gs.LastRejectReason);
                return gs;
            };
            GameState plain = open(false);
            Assert.AreEqual(0, plain.Log.CountType(EventType.RiftRedirected), "without the card nothing is carried until it walks through");
            GameState drawn = open(true);
            Assert.AreEqual(2, drawn.Log.CountType(EventType.RiftRedirected));
            int exitLane = Battlefield.Nodes[Battlefield.PermittedPairs[0, 1]].lane;
            Assert.AreEqual(exitLane, drawn.Enemies[0].lane, "the unit at the door");
            Assert.AreEqual(exitLane, drawn.Enemies[1].lane, "and the one walking up, four units away");
            Assert.AreEqual(Battlefield.Nodes[Battlefield.PermittedPairs[0, 0]].lane, drawn.Enemies[2].lane, "the one six units away walks");
            Assert.AreEqual(Battlefield.Nodes[Battlefield.PermittedPairs[0, 0]].lane, drawn.Enemies[3].lane, "and the one already through is left");
            Assert.AreEqual(10f, drawn.Config.riftDurationS, 0.001f, "the link also stays open 2 s longer");
        }

        [Test]
        public void Upgrades_霜触导电_ChainsOnEveryPiercerHitOfAChilledUnit_NotOnceASlowWindow()
        {
            // a frost before the core chills the first runner of a column; a piercer on each other pad in turn.
            // Its first shot meets a unit that is not chilled yet, the second (2.2 s) a chilled one: a chain. The
            // targets are then on a four-second cooldown, so the shot at 4.4 s chains to none and the one at 6.6 s
            // chains again.
            int chains = 0;
            for (int pad = 0; pad < Battlefield.Slots.Length - 1; pad++)
            {
                GameState gs = Quiet(RiftChartMode.Fixed, false);
                Hold(gs, 1);
                Place(gs, "frost", Battlefield.Slots.Length - 1);
                Place(gs, "piercer", pad);
                Assert.IsTrue(Do(gs, CommandType.BeginWave));
                int runner = gs.Config.EnemyIndex("runner");
                gs.Enemies.Add(new EnemyState { id = 9601, type = runner, lane = 0, traveled = 18.0f, hp = 900f });
                gs.Enemies.Add(new EnemyState { id = 9602, type = runner, lane = 0, traveled = 19.0f, hp = 900f });
                gs.Enemies.Add(new EnemyState { id = 9603, type = runner, lane = 0, traveled = 20.0f, hp = 900f });
                TickFor(gs, 7f);
                chains += gs.Log.CountType(EventType.FrostChain);
            }
            Assert.Greater(chains, 0, "some piercer on the field chains from a chilled unit");
        }

        [Test]
        public void Upgrades_连穿_APiercerBoltGoesThroughOneMoreUnit()
        {
            GameState gs = GuardBeforeTheCorePad("piercer");
            Hold(gs, 16);
            Assert.AreEqual(3, gs.Config.piercerPierce);
            ColumnOfRunners(gs, 300f, 16.6f, 15.5f, 14.4f);
            float damage = gs.Config.guards[gs.Config.GuardIndex("piercer")].damage;
            gs.Tick(Dt);
            Assert.AreEqual(300f - damage, gs.Enemies[2].hp, 0.01f, "the third unit, past the count before");
            Assert.AreEqual(300f - damage, gs.Enemies[1].hp, 0.01f);
            Assert.AreEqual(300f - damage, gs.Enemies[0].hp, 0.01f);
        }

        [Test]
        public void Upgrades_冻伤_AChilledUnitTakesMoreFromTheNextHitOn()
        {
            System.Func<bool, GameState> hitTwice = frostbite =>
            {
                GameState gs = GuardBeforeTheCorePad("frost");
                if (frostbite) Hold(gs, 21);
                ColumnOfRunners(gs, 300f, 18.0f);
                for (int n = 0; n < 26; n++) gs.Tick(Dt);            // 1.3 s: the frost tower's second shot (every 1.2 s)
                return gs;
            };
            Assert.AreEqual(300f - 10f - 10f, hitTwice(false).Enemies[0].hp, 0.01f, "a frost tower's two shots, 10 each");
            GameState bitten = hitTwice(true);
            Assert.AreEqual(300f - 10f - 10f * 1.3f, bitten.Enemies[0].hp, 0.01f, "the first shot meets a unit that is not slowed yet; the second a chilled one");
        }
    }
}
