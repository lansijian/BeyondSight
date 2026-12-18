// One simulated run: commands in, Tick(dt), and everything measured from public state and the event log.
using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using BeyondSight.Core.Rules;

namespace BeyondSight.Sim
{
    public sealed class SimResult
    {
        public string Set, Strategy, Result;
        public int Seed, WavesCleared, CoreEnd, CoreMin = 100, CoreStart = 100;
        public float EndTime;
        public int Kills, Redirects, Activations, Leaks, GuardsPlaced, GuardsDestroyed, KillsOther, LogEvents;
        public int[] LeaksByLane = new int[3];
        public int[] KillsByGuard = new int[3];           // by the guard type of the last direct hit
        public float GuardDamageTaken;
        public bool Timeout;
        public string LogText = "";
        public const int W = 5;                            // index 1..4
        public int[] CrystalWaveStart = new int[W], CrystalWaveEnd = new int[W], CoreWaveStart = new int[W], CoreWaveEnd = new int[W];
        public int[] WaveKills = new int[W], WaveLeaks = new int[W];
        public float[] WaveStartT = new float[W], WaveEndT = new float[W], WaveGuardDamage = new float[W];
        public string[] WaveChart = new string[W];            // the links each wave allowed (empty while the mode is Fixed)
        public readonly List<(float t, int crystals, int core, int alive)> Series = new List<(float, int, int, int)>();

        // ---- rift study (2026-11-25): where a redirected enemy ended, what the guards actually dealt, and the two
        //      resources as flows (spent and gained) rather than as a balance at the end of each wave
        public int EnemiesSpawned;
        public int RedirectedKilled, RedirectedLeaked;         // enemies that went through a link: killed, or reached the core
        public float RedirectedHpSum;                           // life left at the moment of the redirect, as a share of full life, summed
        public float DmgOnRedirected;                           // guard damage dealt to an enemy after it was redirected
        public int GuidedShots;                                 // single-target shots carried to the exit lane while a link was open
        public float GuidedDamage;
        public float[] DmgByGuard = new float[3];              // by the guard type that fired (guided shots count for their guard)
        public float DmgOther;                                  // synergy and chain hits
        public float PathDelta;
        public int RiftEnergySpent, RiftEnergyGained;           // activations, against regen and the top-up at wave settle
        public int CrystalsSpent, CrystalsEarned;               // guards placed, against wave rewards and kill bounties
        public int[] CrystalsByGuard = new int[3];              // crystals spent on each guard type
        // Every link there is: the three outer gates by the three inner gates (2026-11-27; until then only the four
        // of the Fixed table had a cell). Index = entry (L1 0, M1 1, R1 2) * 3 + exit (L2 0, M2 1, R2 2).
        public int[] PairActivations = new int[18], PairRedirects = new int[18];
        public static readonly string[] PairNames = { "L1>L2", "L1>M2", "L1>R2", "M1>L2", "M1>M2", "M1>R2", "R1>L2", "R1>M2", "R1>R2", "L1>M1", "L1>R1", "M1>L1", "M1>R1", "R1>L1", "R1>M1", "L2>L1", "M2>M1", "R2>R1" };
        public int CrystalsEnd;

        // ---- core attack (2026-11-27): what the core's own bolts did, counted apart from every guard
        public int CoreShots, KillsByCore;
        public int PierceHits, ChillHits;                  // units hit by a bolt that went on, and by a chill that spread (candidate rules)
        public int UpgradesTaken;                          // upgrades between waves (2026-11-27) taken in this run, and which
        public readonly List<int> UpgradeIds = new List<int>();
        public float DmgByCore;

        // ---- minion attacks (2026-11-26): who began an attack on a guard and whose landed, by enemy type. A spear
        //      and a melee hit are the same event in the rules (SpearHitGuard); the enemy type tells them apart.
        public int[] SpawnedByEnemy, AttacksByEnemy, GuardHitsByEnemy;
        public float[] GuardDmgByEnemy;

        // ---- entry crossings (2026-11-26): every unit, followed on the lane it was spawned on, until it reaches that
        //      lane's first rift gate (L1, M1 or R1), is carried off by a link, or is gone. Indexed [lane, enemy type].
        //      "Stopped" = it had begun an attack on a guard before the gate and never got past it; "died" = it never
        //      charged and never got past it.
        public int[,] SpawnedOnLane = new int[3, 3], ReachedGate = new int[3, 3], StoppedBeforeGate = new int[3, 3], DiedBeforeGate = new int[3, 3];
        public int[,] ReachedInWave = new int[3, W];       // [lane, wave index 1..4]
        public float FirstStopSum;                          // lane L units that stopped before L1: where (s) each first stopped
        public int FirstStopN;

        // ---- the Boss fight (2026-11-27): whether it came, how long it stood, how far it got, and what it did
        public bool BossFought;                           // the run reached the Boss (the fourth wave was cleared)
        public int CoreAtBoss = -1;                       // the core's life when the prep before it began
        public float BossStartT = -1f, BossT;             // when its wave began; from then to the end of the run
        public float BossHpEnd;                           // its life at the end (0: defeated)
        public int BossPhase;                             // the furthest phase it reached (1, 2 = 断界, 3 = 狂暴)
        public int BossCoreDamage;                        // what it took off the core: its strikes at the forecourt and its slams on empty pads
        public int SlamGuardHits;                         // slams a guard took
        public int EscortsRedirected;                     // of its escorts, those a link carried off
        public string BossBreakExit = "";                 // the gate it broke through to ("" when it never did)
        public float[] BossDmgByGuard = new float[3];     // damage each tower type dealt to the Boss
        public float BossDmgByCore;                       // ... and the core's own bolts
    }

    /// <summary>What one unit did on its own lane, for the entry-crossing counts.</summary>
    public sealed class EntryTrack
    {
        public int type, lane, last;
        public bool done, charged, reached;
        public float firstStop = -1f;
    }

    public static class Runner
    {
        public const float Dt = 0.05f;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>
        /// Plays one run. The full event-log text is kept only when `keepLog` is set (the loghash mode hashes
        /// it at once): a long run logs megabytes, and ten thousand of them do not fit in memory.
        /// </summary>
        public static SimResult Play(string set, string strategy, int seed, float maxSeconds, bool keepLog = false)
        {
            var cfg = NumberSets.Build(set);
            var s = new GameState(cfg, seed, "sim-" + set + "-" + strategy + "-" + seed);
            var st = Strategies.Get(strategy);
            var rng = new Random(seed * 7919 + 13);
            var r = new SimResult { Set = set, Strategy = strategy, Seed = seed, Result = "Running", CoreMin = cfg.coreHp, CoreStart = cfg.coreHp };
            r.SpawnedByEnemy = new int[cfg.enemies.Length];
            r.AttacksByEnemy = new int[cfg.enemies.Length];
            r.GuardHitsByEnemy = new int[cfg.enemies.Length];
            r.GuardDmgByEnemy = new float[cfg.enemies.Length];
            var laneOf = new Dictionary<int, int>();        // enemy id -> lane at the end of the previous tick
            var lastHitBy = new Dictionary<int, int>();     // enemy id -> guard type of its last direct or guided hit
            var redirected = new HashSet<int>();             // enemy ids that went through a link
            var escorts = new HashSet<int>();                 // the escorts of the Boss (2026-11-27), by id
            // Entry crossings (2026-11-26): each unit is followed on the lane it spawned on until it reaches that lane's
            // first rift gate, leaves the lane through a link, or is gone.
            var entryGates = new[] { Battlefield.Nodes[0], Battlefield.Nodes[2], Battlefield.Nodes[4] };   // L1, M1, R1
            var tracks = new Dictionary<int, EntryTrack>();
            void Close(EntryTrack tr)
            {
                tr.done = true;
                if (tr.lane < 0 || tr.lane > 2 || tr.type < 0 || tr.type > 2) return;
                if (tr.charged)
                {
                    r.StoppedBeforeGate[tr.lane, tr.type]++;
                    if (tr.lane == 0) { r.FirstStopSum += tr.firstStop; r.FirstStopN++; }
                }
                else r.DiedBeforeGate[tr.lane, tr.type]++;
            }
            int wave = 0, cursor = 0;
            float nextSample = 0f, guardDmgAtWaveStart = 0f;
            var ev = s.Log.Events;

            void EndWave(int w, float time)
            {
                if (w < 1 || w >= SimResult.W) return;
                r.WaveEndT[w] = time;
                r.CrystalWaveEnd[w] = s.Crystals;
                r.CoreWaveEnd[w] = s.CoreHp;
                r.WaveGuardDamage[w] = r.GuardDamageTaken - guardDmgAtWaveStart;
                if (w > r.WavesCleared) r.WavesCleared = w;
            }

            int ticks = (int)(maxSeconds / Dt);
            for (int t = 0; t < ticks && s.Result == BeyondSight.Core.Rules.RunResult.Running; t++)
            {
                int energy0 = s.RiftEnergy;
                st.Act(s, rng);
                int energy1 = s.RiftEnergy;                  // an activation spends, then the tick may regenerate
                if (energy1 < energy0) r.RiftEnergySpent += energy0 - energy1;
                s.Tick(Dt);
                if (s.RiftEnergy > energy1) r.RiftEnergyGained += s.RiftEnergy - energy1;

                while (cursor < ev.Count)
                {
                    GameEvent e = ev[cursor++];
                    string p = e.payload ?? "";
                    switch (e.type)
                    {
                        case EventType.WaveStarted:
                            wave = s.WaveIndex;
                            if (wave >= 1 && wave < SimResult.W)
                            {
                                r.WaveStartT[wave] = e.time;
                                r.CoreWaveStart[wave] = s.CoreHp;
                                r.CrystalWaveStart[wave] = s.Crystals;
                                r.WaveChart[wave] = s.ChartText();
                            }
                            guardDmgAtWaveStart = r.GuardDamageTaken;
                            break;
                        case EventType.WaveCleared:
                            EndWave(wave, e.time);
                            break;
                        case EventType.EnemySpawned:
                            if (!p.StartsWith("boss", StringComparison.Ordinal))
                            {
                                r.EnemiesSpawned++;
                                int spawnType = s.Config.EnemyIndex(p.Split(' ')[0]);   // "<enemy id> lane=<n> id=<n>"
                                if (spawnType >= 0 && spawnType < r.SpawnedByEnemy.Length) r.SpawnedByEnemy[spawnType]++;
                                if (p.EndsWith(" escort", StringComparison.Ordinal)) escorts.Add(IntAfter(p, "id="));
                            }
                            break;
                        // ---- the Boss fight (2026-11-27)
                        case EventType.BossIncoming:
                            r.BossFought = true;
                            r.CoreAtBoss = s.CoreHp;
                            break;
                        case EventType.BossSpawned:
                            r.BossStartT = e.time;
                            r.BossPhase = 1;
                            break;
                        case EventType.BossBreakTelegraph:
                            r.BossPhase = Math.Max(r.BossPhase, 2);
                            r.BossBreakExit = TextAfter(p, "exit=");
                            break;
                        case EventType.BossPhase3:
                            r.BossPhase = 3;
                            break;
                        case EventType.BossSlamHit:
                            if (p.Contains(" guard -")) r.SlamGuardHits++;
                            else r.BossCoreDamage += Math.Max(0, IntAfter(p, "core -"));
                            break;
                        case EventType.BossStrike:
                            r.BossCoreDamage += Math.Max(0, IntAfter(p, "core -"));
                            break;
                        case EventType.GuardPlaced:
                        {
                            r.GuardsPlaced++;
                            int cost = IntAfter(p, " -"), slot = IntAfter(p, "slot ");      // "<guard> at slot 2 -35"
                            r.CrystalsSpent += cost;
                            if (slot >= 0 && slot < s.Guards.Length && s.Guards[slot] != null && s.Guards[slot].type < r.CrystalsByGuard.Length)
                                r.CrystalsByGuard[s.Guards[slot].type] += cost;
                            break;
                        }
                        case EventType.WaveRewardPaid:
                            r.CrystalsEarned += IntAfter(p, "+");           // "wave 1 +57 crystals=..."
                            break;
                        case EventType.GuardHit:
                        {
                            // "guard=<type> slot=<n> -> enemy=<id> dmg=<n> ..." (or "guided guard=<type> ..." for a shot
                            // an open link carried to the exit lane; "pierce guard=" / "chill guard=" for the units a
                            // bolt went on to or a chill spread to, candidate rules of 2026-11-27); synergy and chain
                            // hits name no guard type; the core's own bolt reads "core -> enemy=<id> ...".
                            // -2 in lastHitBy is the core.
                            int id = IntAfter(p, "enemy=");
                            float dmg = FloatAfter(p, "dmg=");
                            bool onBoss = id >= 0 && id == s.BossEnemyId;
                            if (p.StartsWith("core ", StringComparison.Ordinal))
                            {
                                r.DmgByCore += dmg;
                                lastHitBy[id] = -2;
                                if (onBoss) r.BossDmgByCore += dmg;
                            }
                            else
                            {
                                bool namesGuard = p.StartsWith("guard=", StringComparison.Ordinal) || p.StartsWith("guided guard=", StringComparison.Ordinal) ||
                                                  p.StartsWith("pierce guard=", StringComparison.Ordinal) || p.StartsWith("chill guard=", StringComparison.Ordinal);
                                int type = namesGuard ? IntAfter(p, "guard=") : -1;
                                if (type >= 0 && type < r.DmgByGuard.Length) r.DmgByGuard[type] += dmg; else { type = -1; r.DmgOther += dmg; }
                                if (onBoss && type >= 0) r.BossDmgByGuard[type] += dmg;
                                if (p.StartsWith("guided", StringComparison.Ordinal)) { r.GuidedShots++; r.GuidedDamage += dmg; }
                                if (type >= 0) lastHitBy[id] = type;
                            }
                            if (p.StartsWith("pierce ", StringComparison.Ordinal)) r.PierceHits++;
                            if (p.StartsWith("chill ", StringComparison.Ordinal)) r.ChillHits++;
                            if (redirected.Contains(id)) r.DmgOnRedirected += dmg;
                            break;
                        }
                        case EventType.CoreShot:
                            r.CoreShots++;
                            break;
                        case EventType.UpgradeChosen:                       // "upgrade=<id> <name> after wave <n>"
                            r.UpgradesTaken++;
                            r.UpgradeIds.Add(IntAfter(p, "upgrade="));
                            break;
                        case EventType.EnemyKilled:
                        {
                            int id = IntAfter(p, "enemy=");
                            int by = lastHitBy.TryGetValue(id, out var g) ? g : -1;
                            if (by == -2) r.KillsByCore++;
                            else if (by >= 0 && by < r.KillsByGuard.Length) r.KillsByGuard[by]++; else r.KillsOther++;
                            r.Kills++;
                            r.CrystalsEarned += s.Config.killBounty;
                            if (redirected.Contains(id)) r.RedirectedKilled++;
                            if (wave >= 1 && wave < SimResult.W) r.WaveKills[wave]++;
                            break;
                        }
                        case EventType.CoreHit:
                        {
                            // "enemy=<id> -<damage> core=<hp>"; boss slams read "boss slam ..." and have no enemy id
                            int id = IntAfter(p, "enemy=");
                            if (id >= 0)
                            {
                                int lane = laneOf.TryGetValue(id, out var l) ? l : -1;
                                if (lane >= 0 && lane < r.LeaksByLane.Length) r.LeaksByLane[lane]++;
                                r.Leaks++;
                                if (redirected.Contains(id)) r.RedirectedLeaked++;
                                if (wave >= 1 && wave < SimResult.W) r.WaveLeaks[wave]++;
                            }
                            break;
                        }
                        case EventType.SpearTelegraph:
                        {
                            // "enemy=<id> type=<enemy type> slot=<n> charge=<s>s": an attack on a guard has begun
                            int type = IntAfter(p, "type=");
                            if (type >= 0 && type < r.AttacksByEnemy.Length) r.AttacksByEnemy[type]++;
                            break;
                        }
                        case EventType.SpearHitGuard:
                        {
                            // "... type=<enemy type> slot=<n> -<damage>": a spear or a melee hit that landed
                            float dmg = DmgAtEnd(p);
                            r.GuardDamageTaken += dmg;
                            int type = IntAfter(p, "type=");
                            if (type >= 0 && type < r.GuardHitsByEnemy.Length)
                            {
                                r.GuardHitsByEnemy[type]++;
                                r.GuardDmgByEnemy[type] += dmg;
                            }
                            break;
                        }
                        case EventType.GuardDestroyed:
                            r.GuardsDestroyed++;
                            break;
                        case EventType.RiftActivated:
                        {
                            r.Activations++;
                            int pi = PairIndex(p);
                            if (pi >= 0) r.PairActivations[pi]++;
                            break;
                        }
                        case EventType.RiftRedirected:
                        {
                            // "enemy=<id> via L1>M2 (visit locked serial=N)"
                            r.Redirects++;
                            int id = IntAfter(p, "enemy=");
                            redirected.Add(id);
                            if (escorts.Contains(id)) r.EscortsRedirected++;
                            foreach (var en in s.Enemies)
                                if (en.id == id) { r.RedirectedHpSum += en.hp / s.Config.enemies[en.type].hp; break; }
                            int via = p.IndexOf("via ", StringComparison.Ordinal);
                            int pj = via >= 0 ? PairIndex(p.Substring(via + 4)) : -1;
                            if (pj >= 0)
                            {
                                r.PairRedirects[pj]++;
                                string[] pair = SimResult.PairNames[pj].Split('>');
                                float Left(string gate)
                                {
                                    var n = Array.Find(Battlefield.Nodes, x => x.name == gate);
                                    return Battlefield.Lanes[n.lane].totalLength - n.s;
                                }
                                r.PathDelta += Left(pair[1]) - Left(pair[0]);
                            }
                            break;
                        }
                        case EventType.ProjectileReturn:
                            break;                                   // counted on its GuardHit line, where the damage is
                        case EventType.Victory:
                            EndWave(wave, e.time);       // the last wave pays its reward and ends the run in the same tick
                            r.Result = "Victory";
                            break;
                        case EventType.Defeat:
                            r.Result = "Defeat";
                            break;
                    }
                }

                laneOf.Clear();
                foreach (var en in s.Enemies) laneOf[en.id] = en.lane;

                // ---- entry crossings
                foreach (var en in s.Enemies)
                {
                    if (!tracks.TryGetValue(en.id, out var tr))
                    {
                        tr = new EntryTrack { type = en.type, lane = en.lane };
                        tracks[en.id] = tr;
                        if (tr.lane >= 0 && tr.lane < 3 && tr.type >= 0 && tr.type < 3) r.SpawnedOnLane[tr.lane, tr.type]++;
                    }
                    tr.last = t;
                    if (tr.done) continue;
                    if (en.lane != tr.lane) tr.reached = true;     // carried off by a link: it went through the gate
                    else if (!tr.charged && en.charging) { tr.charged = true; tr.firstStop = en.traveled; }
                    if (!tr.reached && en.traveled >= entryGates[tr.lane].s) tr.reached = true;
                    if (tr.reached)
                    {
                        tr.done = true;
                        if (tr.lane >= 0 && tr.lane < 3 && tr.type >= 0 && tr.type < 3) r.ReachedGate[tr.lane, tr.type]++;
                        if (tr.lane >= 0 && tr.lane <= 2 && s.WaveIndex >= 1 && s.WaveIndex < SimResult.W) r.ReachedInWave[tr.lane, s.WaveIndex]++;
                    }
                }
                foreach (var tr in tracks.Values)
                    if (!tr.done && tr.last < t - 1) Close(tr);     // no longer in the rules: it died

                if (s.Time >= nextSample)
                {
                    r.Series.Add((nextSample, s.Crystals, s.CoreHp, s.Enemies.Count));
                    nextSample += 1f;
                }
                if (s.CoreHp < r.CoreMin) r.CoreMin = s.CoreHp;
            }

            if (s.Result == BeyondSight.Core.Rules.RunResult.Running) { r.Timeout = true; r.Result = "Timeout"; }
            if (r.BossFought)
            {
                r.BossT = Math.Max(0f, s.Time - Math.Max(0f, r.BossStartT));
                r.BossHpEnd = s.BossHp;
            }
            foreach (var tr in tracks.Values) if (!tr.done) Close(tr);   // units still on the field when the run ended
            r.CoreEnd = s.CoreHp;
            r.EndTime = s.Time;
            r.LogEvents = ev.Count;
            r.CrystalsEnd = s.Crystals;
            if (keepLog) r.LogText = s.Log.ToText();
            return r;
        }

        // The integer written right after `key` (-1 when absent).
        static int IntAfter(string s, string key)
        {
            int i = s.IndexOf(key, StringComparison.Ordinal);
            if (i < 0) return -1;
            i += key.Length;
            int j = i;
            while (j < s.Length && char.IsDigit(s[j])) j++;
            return int.TryParse(s.Substring(i, j - i), NumberStyles.Integer, Inv, out var v) ? v : -1;
        }

        // The non-negative number written right after `key` (0 when absent or not a number).
        static float FloatAfter(string s, string key)
        {
            int i = s.IndexOf(key, StringComparison.Ordinal);
            if (i < 0) return 0f;
            i += key.Length;
            int j = i;
            while (j < s.Length && (char.IsDigit(s[j]) || s[j] == '.')) j++;
            return float.TryParse(s.Substring(i, j - i), NumberStyles.Float, Inv, out var v) ? v : 0f;
        }

        // The word written right after `key`, up to the first space ("" when absent).
        static string TextAfter(string s, string key)
        {
            int i = s.IndexOf(key, StringComparison.Ordinal);
            if (i < 0) return "";
            i += key.Length;
            int j = s.IndexOf(' ', i);
            return j < 0 ? s.Substring(i) : s.Substring(i, j - i);
        }

        // The cell of a link written as "L1>M2" (a name is read up to the first space or bracket): entry * 3 + exit.
        // -1 for anything that is not an outer gate followed by an inner gate.
        static int PairIndex(string text)
        {
            string name = text;
            int end = name.IndexOfAny(new[] { ' ', '(' });
            if (end >= 0) name = name.Substring(0, end);
            string[] parts = name.Split('>');
            if (parts.Length != 2) return -1;
            int entry = -1, exit = -1;
            for (int i = 0; i < Battlefield.Nodes.Length; i++)
            {
                if (Battlefield.Nodes[i].name == parts[0]) entry = i;
                if (Battlefield.Nodes[i].name == parts[1]) exit = i;
            }
            return Array.IndexOf(SimResult.PairNames, name);
        }

        // "... slot=3 -5": the damage is the number after the last " -".
        static float DmgAtEnd(string s)
        {
            int k = s.LastIndexOf(" -", StringComparison.Ordinal);
            return k >= 0 && float.TryParse(s.Substring(k + 2), NumberStyles.Float, Inv, out var v) ? v : 0f;
        }

        // ------------------------------------------------------------------ CSV rows

        static string N(float f) => f.ToString("0.##", Inv);
        static string Reached(float t) => t > 0f ? "1" : "0";

        public static string RunHeader() =>
            "set,strategy,seed,result,wavesCleared,coreEnd,coreMin,endTimeS,kills,killsBolt,killsPiercer,killsFrost,killsOther," +
            "leaks,leakL,leakM,leakR,redirects,riftActivations,guardsPlaced,guardsDestroyed,guardDamageTaken," +
            "crystalsAfterW1,crystalsAfterW2,crystalsAfterW3,crystalsAfterW4,timeout," +
            // rift study columns (appended, so the columns above keep their positions)
            "enemiesSpawned,redirectedKilled,redirectedLeaked,redirectedLifeLeftSum,dmgOnRedirected,guidedShots,guidedDamage," +
            "dmgBolt,dmgPiercer,dmgFrost,dmgOther,riftEnergySpent,riftEnergyGained,crystalsSpent,crystalsEarned,crystalsEnd," +
            // the core's own bolts (2026-11-27), then every link: entries L1 M1 R1, each by the exits L2 M2 R2
            "coreShots,dmgCore,killsCore," +
            "actL1L2,actL1M2,actL1R2,actM1L2,actM1M2,actM1R2,actR1L2,actR1M2,actR1R2," +
            "redL1L2,redL1M2,redL1R2,redM1L2,redM1M2,redM1R2,redR1L2,redR1M2,redR1R2," +
            // minion attacks (appended): enemy types 0 runner, 1 armoured, 2 spearman, 3 the boss
            "spawnedRunner,spawnedArmored,spawnedSpearman,spawnedOther," +
            "attacksRunner,attacksArmored,attacksSpearman,attacksOther," +
            "guardHitRunner,guardHitArmored,guardHitSpearman,guardHitOther," +
            // the candidate rules of 2026-11-27 (appended): hits of a bolt that went on through a unit, and of a chill that spread
            "pierceHits,chillHits," +
            // upgrades between waves (2026-11-27, appended): how many were taken, and their ids joined by '|'
            "upgradesTaken,upgradeIds," +
            // the Boss fight (2026-11-27, appended)
            "bossFought,coreAtBoss,bossT,bossHpEnd,bossPhase,bossCoreDmg,slamGuardHits,escortsRedirected,breakExit," +
            "bossDmgBolt,bossDmgPiercer,bossDmgFrost,bossDmgCore,pathDelta,gathered,returned";

        public static string RunRow(SimResult r)
        {
            var cells = new List<object>
            {
                r.Set, r.Strategy, r.Seed, r.Result, r.WavesCleared, r.CoreEnd, r.CoreMin, N(r.EndTime), r.Kills,
                r.KillsByGuard[0], r.KillsByGuard[1], r.KillsByGuard[2], r.KillsOther,
                r.Leaks, r.LeaksByLane[0], r.LeaksByLane[1], r.LeaksByLane[2], r.Redirects, r.Activations,
                r.GuardsPlaced, r.GuardsDestroyed, N(r.GuardDamageTaken),
                End(r, 1), End(r, 2), End(r, 3), End(r, 4), r.Timeout ? 1 : 0,
                r.EnemiesSpawned, r.RedirectedKilled, r.RedirectedLeaked, N(r.RedirectedHpSum), N(r.DmgOnRedirected), r.GuidedShots, N(r.GuidedDamage),
                N(r.DmgByGuard[0]), N(r.DmgByGuard[1]), N(r.DmgByGuard[2]), N(r.DmgOther),
                r.RiftEnergySpent, r.RiftEnergyGained, r.CrystalsSpent, r.CrystalsEarned, r.CrystalsEnd,
                r.CoreShots, N(r.DmgByCore), r.KillsByCore,
                r.PairActivations[0], r.PairActivations[1], r.PairActivations[2], r.PairActivations[3], r.PairActivations[4], r.PairActivations[5], r.PairActivations[6], r.PairActivations[7], r.PairActivations[8],
                r.PairRedirects[0], r.PairRedirects[1], r.PairRedirects[2], r.PairRedirects[3], r.PairRedirects[4], r.PairRedirects[5], r.PairRedirects[6], r.PairRedirects[7], r.PairRedirects[8],
            };
            cells.AddRange(Four(r.SpawnedByEnemy));       // one cell per enemy type, not one joined cell
            cells.AddRange(Four(r.AttacksByEnemy));
            cells.AddRange(Four(r.GuardHitsByEnemy));
            cells.Add(r.PierceHits); cells.Add(r.ChillHits);
            cells.Add(r.UpgradesTaken); cells.Add(string.Join("|", r.UpgradeIds));
            cells.Add(r.BossFought ? 1 : 0); cells.Add(r.BossFought ? (object)r.CoreAtBoss : ""); cells.Add(r.BossFought ? (object)N(r.BossT) : ""); cells.Add(r.BossFought ? (object)N(r.BossHpEnd) : "");
            cells.Add(r.BossFought ? (object)r.BossPhase : ""); cells.Add(r.BossCoreDamage); cells.Add(r.SlamGuardHits); cells.Add(r.EscortsRedirected); cells.Add(r.BossBreakExit);
            cells.Add(N(r.BossDmgByGuard[0])); cells.Add(N(r.BossDmgByGuard[1])); cells.Add(N(r.BossDmgByGuard[2])); cells.Add(N(r.BossDmgByCore));
            cells.Add(N(r.PathDelta)); cells.Add(r.PairRedirects.Skip(9).Take(6).Sum()); cells.Add(r.PairRedirects.Skip(15).Sum());
            return Csv.Row(cells.ToArray());
        }

        // The four enemy-type slots as separate cells (a missing slot is 0).
        static IEnumerable<object> Four(int[] a)
        {
            for (int i = 0; i < 4; i++) yield return a != null && i < a.Length ? (object)a[i] : 0;
        }

        static object End(SimResult r, int w) => r.WaveEndT[w] > 0f ? (object)r.CrystalWaveEnd[w] : "";

        public static string WaveHeader() =>
            "set,strategy,seed,wave,startS,endS,durationS,coreStart,coreEnd,leaks,kills,guardDamage,crystalsStart,crystalsEnd,ended,chart";

        public static IEnumerable<string> WaveRows(SimResult r)
        {
            for (int w = 1; w < SimResult.W; w++)
            {
                if (r.WaveStartT[w] <= 0f) continue;
                bool ended = r.WaveEndT[w] > 0f;
                yield return Csv.Row(r.Set, r.Strategy, r.Seed, w, N(r.WaveStartT[w]), ended ? N(r.WaveEndT[w]) : "",
                    ended ? N(r.WaveEndT[w] - r.WaveStartT[w]) : "", r.CoreWaveStart[w], ended ? (object)r.CoreWaveEnd[w] : "",
                    r.WaveLeaks[w], r.WaveKills[w], N(r.WaveGuardDamage[w]), r.CrystalWaveStart[w], ended ? (object)r.CrystalWaveEnd[w] : "", ended ? 1 : 0,
                    r.WaveChart[w] ?? "");
            }
        }
    }
}
