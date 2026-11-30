// The rift study: one build under every rift policy, compared seed by seed.
//
// The rules draw random numbers only when a wave starts (to build its spawn plan), so for one seed every policy
// faces the same enemies on the same lanes at the same moments. A difference between two policies is therefore
// read per seed, not only as an average over the batch.
//
// [SIM] evidence only: headless scripted runs on the rules core, not Player runs and not human play.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using BeyondSight.Core.Rules;

namespace BeyondSight.Sim
{
    public static class RiftStudy
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        public static readonly string[] Order = { "none", "blind", "best", "sensible", "sensible2", "wrong" };

        public static string PolicyOf(string strategy)
        {
            strategy = Strategies.BaseName(strategy);   // what a run did with the upgrades does not change its build
            string rift;
            var e = Strategies.Entry(strategy);
            if (e == null)
            {
                // "at.<placements>[.<rift policy>]": a build written out in the name (Strategies.Get), no registry entry
                if (!strategy.StartsWith("at.", StringComparison.Ordinal)) return "";
                string[] part = strategy.Split('.');
                rift = part.Length > 2 ? part[2] : "none";
            }
            else rift = e.Value.rift;
            switch (rift)
            {
                case "none": return "none";
                case "greedy": return "blind";
                default: return rift;
            }
        }

        public static string BuildOf(string strategy)
        {
            strategy = Strategies.BaseName(strategy);
            var e = Strategies.Entry(strategy);
            if (e != null) return e.Value.plan;
            return strategy.StartsWith("at.", StringComparison.Ordinal) ? "at:" + strategy.Split('.')[1] : strategy;
        }

        public static bool Studied(string strategy) => PolicyOf(strategy) == "sensible" || PolicyOf(strategy) == "wrong";

        static double Mean(IEnumerable<double> x) { var a = x.ToArray(); return a.Length == 0 ? double.NaN : a.Average(); }
        static string N(double d) => double.IsNaN(d) ? "" : d.ToString("0.##", Inv);
        static string P(double d) => double.IsNaN(d) ? "" : d.ToString("0.0%", Inv);

        public sealed class Cell
        {
            public string Set, Build, Policy, Strategy;
            public List<SimResult> Rows = new List<SimResult>();
            public Dictionary<int, SimResult> NoRift;       // the same build without the rift, by seed
        }

        /// <summary>One cell per set x build x policy (a policy appears once per build).</summary>
        public static List<Cell> Cells(List<SimResult> all)
        {
            var cells = new List<Cell>();
            foreach (var set in all.Select(r => r.Set).Distinct())
            {
                var inSet = all.Where(r => r.Set == set).ToList();
                foreach (var build in inSet.Select(r => BuildOf(r.Strategy)).Distinct())
                {
                    var inBuild = inSet.Where(r => BuildOf(r.Strategy) == build).ToList();
                    var noRift = inBuild.Where(r => PolicyOf(r.Strategy) == "none").GroupBy(r => r.Strategy).FirstOrDefault();
                    foreach (var g in inBuild.GroupBy(r => PolicyOf(r.Strategy)))
                    {
                        var c = new Cell { Set = set, Build = build, Policy = g.Key, Strategy = g.Key + ":" + string.Join("|", g.Select(r => r.Strategy).Distinct()) };
                        c.Rows = g.ToList();
                        if (noRift != null && g.Key != "none") c.NoRift = noRift.ToDictionary(r => r.Seed);
                        cells.Add(c);
                    }
                }
            }
            return cells;
        }

        static int Lost(SimResult r) => r.CoreStart - r.CoreEnd;
        static double DmgTotal(SimResult r) => r.DmgByGuard.Sum() + r.DmgOther;

        public static string Header() =>
            "set,build,riftPolicy,strategy,runs,winRate,coreEndMedian,coreEndMean,coreLostMean,leaksMean,killsMean," +
            "activationsMean,redirectsMean,redirectsPerActivation,redirectedKilled,redirectedLeaked,redirectedKilledShare," +
            "lifeLeftAtRedirectMean,dmgOnRedirectedMean,guidedShotsMean,guidedDamageMean," +
            "dmgBoltShare,dmgPiercerShare,dmgFrostShare,dmgBoltPerCrystal,dmgPiercerPerCrystal,dmgFrostPerCrystal," +
            "energySpentMean,energyGainedMean,energySpentPerRedirect,crystalsSpentMean,crystalsEarnedMean,crystalsEndMean," +
            "coreLostPer100CrystalsSpent,coreVsNoRiftMean,seedsBetter,seedsSame,seedsWorse,leaksVsNoRiftMean";

        public static IEnumerable<string> Rows(List<Cell> cells)
        {
            foreach (var c in cells.OrderBy(c => c.Set, StringComparer.Ordinal).ThenBy(c => c.Build, StringComparer.Ordinal).ThenBy(c => Array.IndexOf(Order, c.Policy)))
            {
                var rows = c.Rows;
                int n = rows.Count;
                var core = rows.Select(r => r.CoreEnd).OrderBy(x => x).ToArray();
                int redirected = rows.Sum(r => r.RedirectedKilled + r.RedirectedLeaked);
                int activations = rows.Sum(r => r.Activations), redirects = rows.Sum(r => r.Redirects);
                double total = rows.Sum(r => DmgTotal(r));
                double[] spentBy = { rows.Sum(r => r.CrystalsByGuard[0]), rows.Sum(r => r.CrystalsByGuard[1]), rows.Sum(r => r.CrystalsByGuard[2]) };
                double energySpent = rows.Sum(r => r.RiftEnergySpent);
                double spent = rows.Sum(r => r.CrystalsSpent);
                int better = 0, same = 0, worse = 0;
                var dCore = new List<double>(); var dLeaks = new List<double>();
                if (c.NoRift != null)
                    foreach (var r in rows)
                    {
                        if (!c.NoRift.TryGetValue(r.Seed, out var b)) continue;
                        int d = r.CoreEnd - b.CoreEnd;
                        if (d > 0) better++; else if (d < 0) worse++; else same++;
                        dCore.Add(d);
                        dLeaks.Add(r.Leaks - b.Leaks);
                    }
                yield return Csv.Row(
                    c.Set, c.Build, c.Policy, c.Strategy, n, P(Stats.WinRate(rows)), Stats.Quantile(core, 0.5), N(rows.Average(r => r.CoreEnd)),
                    N(rows.Average(r => Lost(r))), N(rows.Average(r => r.Leaks)), N(rows.Average(r => r.Kills)),
                    N((double)activations / n), N((double)redirects / n), activations > 0 ? N((double)redirects / activations) : "",
                    rows.Sum(r => r.RedirectedKilled), rows.Sum(r => r.RedirectedLeaked), redirected > 0 ? P((double)rows.Sum(r => r.RedirectedKilled) / redirected) : "",
                    redirected > 0 ? N(rows.Sum(r => r.RedirectedHpSum) / redirected) : "", N(rows.Average(r => r.DmgOnRedirected)), N(rows.Average(r => r.GuidedShots)), N(rows.Average(r => r.GuidedDamage)),
                    total > 0 ? P(rows.Sum(r => r.DmgByGuard[0]) / total) : "", total > 0 ? P(rows.Sum(r => r.DmgByGuard[1]) / total) : "", total > 0 ? P(rows.Sum(r => r.DmgByGuard[2]) / total) : "",
                    spentBy[0] > 0 ? N(rows.Sum(r => r.DmgByGuard[0]) / spentBy[0]) : "", spentBy[1] > 0 ? N(rows.Sum(r => r.DmgByGuard[1]) / spentBy[1]) : "", spentBy[2] > 0 ? N(rows.Sum(r => r.DmgByGuard[2]) / spentBy[2]) : "",
                    N(rows.Average(r => r.RiftEnergySpent)), N(rows.Average(r => r.RiftEnergyGained)), redirects > 0 ? N(energySpent / redirects) : "",
                    N(spent / n), N(rows.Average(r => r.CrystalsEarned)), N(rows.Average(r => r.CrystalsEnd)),
                    spent > 0 ? N(100.0 * rows.Sum(r => Lost(r)) / spent) : "",
                    Mean(dCore), better, same, worse, Mean(dLeaks));
            }
        }

        public static string PairHeader() => "set,build,riftPolicy,strategy,pair,activations,redirects,redirectsPerActivation";

        public static IEnumerable<string> PairRows(List<Cell> cells)
        {
            foreach (var c in cells)
                for (int p = 0; p < SimResult.PairNames.Length; p++)
                {
                    int a = c.Rows.Sum(r => r.PairActivations[p]), d = c.Rows.Sum(r => r.PairRedirects[p]);
                    if (a == 0) continue;
                    yield return Csv.Row(c.Set, c.Build, c.Policy, c.Strategy, SimResult.PairNames[p], a, d, a > 0 ? N((double)d / a) : "");
                }
        }

        /// <summary>
        /// The fire gain of every link there is for each build with all its guards placed: what an enemy walking
        /// to the entry would still meet on its own lane, against what it meets from the exit on. This is the
        /// geometric reason behind the policies' choices (Coverage: a heuristic, see there). Until 2026-11-27 only
        /// the four pairs of the Fixed table were listed; now it is each of the three outer gates by each of the
        /// three inner gates, whichever links the wave's chart allows.
        /// </summary>
        public static string GainHeader() => "set,build,guards,pair,enemy,stayPathUnits,linkPathUnits,stayDamage,linkDamage,gain";

        public static IEnumerable<string> GainRows(IEnumerable<string> sets, IEnumerable<string> strategies)
        {
            foreach (var set in sets)
            {
                foreach (var build in strategies.Select(r => BuildOf(r)).Distinct())
                {
                    var cfg = NumberSets.Build(set + "+start=99999");
                    cfg.crystalsStart = 99999;
                    var s = new GameState(cfg, 1, "gain-" + set + "-" + build);
                    var plan = Strategies.PlanFor(build);
                    for (int i = 0; i < 16 && plan.TryPlace(s, new Random(1)); i++) { }
                    var coverage = new Coverage();
                    string guards = coverage.Describe(s);
                    for (int a = 0; a < Battlefield.Entries.Length; a++)
                        for (int b = 0; b < Battlefield.Exits.Length; b++)
                        {
                            var entry = Battlefield.Nodes[Battlefield.Entries[a]];
                            var exit = Battlefield.Nodes[Battlefield.Exits[b]];
                        for (int t = 0; t < cfg.enemies.Length; t++)
                        {
                            if (cfg.enemies[t].coreDamage <= 0) continue;
                            float stay = coverage.Damage(s, t, entry.lane, entry.s), link = coverage.Damage(s, t, exit.lane, exit.s);
                            yield return Csv.Row(set, build, guards, entry.name + ">" + exit.name, cfg.enemies[t].id,
                                N(Battlefield.Lanes[entry.lane].totalLength - entry.s), N(Battlefield.Lanes[exit.lane].totalLength - exit.s),
                                N(stay), N(link), N(link - stay));
                        }
                    }
                }
            }
        }

        // ------------------------------------------------------------------ markdown

        public static string Markdown(List<SimResult> all)
        {
            if (!all.Any(r => Studied(r.Strategy))) return "";
            var sb = new StringBuilder();
            var cells = Cells(all);
            sb.AppendLine("## Rift study: one build under every rift policy, paired by seed").AppendLine();
            sb.AppendLine("Label: **[SIM]**. For one seed every policy meets the same spawn plan, so each row is compared with the same build without the rift, seed by seed. `core vs none` is the mean of (core at the end with the policy) minus (core at the end without); better / same / worse count the seeds.");
            sb.AppendLine("Policies: `none` never opens a link. `blind` opens the first permitted pair (L1 > M2) whenever the rules allow: the Player's scripted player. `best` opens the pair whose entry has the most enemies walking up to it. `sensible` opens the pair with the largest fire gain for the enemies about to cross an entry, and only when that gain is positive (`sensible2` waits for two). `wrong` opens the pair with the most negative gain when one is harmful.");
            sb.AppendLine("Redirected enemies are counted by how they left the field. Guard damage attributes a hit to the guard type that fired, including guided shots (single-target shots that an open link carries to the exit lane).").AppendLine();
            foreach (var set in cells.Select(c => c.Set).Distinct())
            {
                sb.AppendLine("### Number set: " + set).AppendLine();
                sb.AppendLine("| build | rift policy | core at end: median | mean | core vs none: mean (better / same / worse seeds) | core lost | leaks | redirects per run | redirected: killed / reached core | life left at redirect | guided shots | energy spent / gained | crystals left | damage share bolt / piercer / frost |");
                sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|---|---|---|");
                foreach (var c in cells.Where(c => c.Set == set).OrderBy(c => c.Build, StringComparer.Ordinal).ThenBy(c => Array.IndexOf(Order, c.Policy)))
                    sb.AppendLine(Row(c));
                sb.AppendLine();
            }
            return sb.ToString();
        }

        static string Row(Cell c)
        {
            var rows = c.Rows;
            var core = rows.Select(r => r.CoreEnd).OrderBy(x => x).ToArray();
            int redirected = rows.Sum(r => r.RedirectedKilled + r.RedirectedLeaked), redirects = rows.Sum(r => r.Redirects);
            double total = rows.Sum(r => DmgTotal(r));
            int better = 0, same = 0, worse = 0; double dCore = double.NaN;
            if (c.NoRift != null)
            {
                var d = new List<double>();
                foreach (var r in rows)
                {
                    if (!c.NoRift.TryGetValue(r.Seed, out var b)) continue;
                    d.Add(r.CoreEnd - b.CoreEnd);
                    if (r.CoreEnd > b.CoreEnd) better++; else if (r.CoreEnd < b.CoreEnd) worse++; else same++;
                }
                dCore = Mean(d);
            }
            return "| " + c.Build + " | " + c.Policy + " | " + Stats.Quantile(core, 0.5) + " | " + N(rows.Average(r => r.CoreEnd)) +
                   " | " + (double.IsNaN(dCore) ? "-" : N(dCore) + " (" + better + " / " + same + " / " + worse + ")") +
                   " | " + N(rows.Average(r => Lost(r))) + " | " + N(rows.Average(r => r.Leaks)) + " | " + N((double)redirects / rows.Count) +
                   " | " + rows.Sum(r => r.RedirectedKilled) + " / " + rows.Sum(r => r.RedirectedLeaked) +
                   " | " + (redirected > 0 ? P(rows.Sum(r => r.RedirectedHpSum) / redirected) : "-") +
                   " | " + N(rows.Average(r => r.GuidedShots)) + " | " + N(rows.Average(r => r.RiftEnergySpent)) + " / " + N(rows.Average(r => r.RiftEnergyGained)) +
                   " | " + N(rows.Average(r => r.CrystalsEnd)) +
                   " | " + (total > 0 ? P(rows.Sum(r => r.DmgByGuard[0]) / total) + " / " + P(rows.Sum(r => r.DmgByGuard[1]) / total) + " / " + P(rows.Sum(r => r.DmgByGuard[2]) / total) : "-") + " |";
        }
    }
}
