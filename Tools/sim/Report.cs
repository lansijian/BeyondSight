// Aggregates over the simulated runs: summary, crystal curve, target ranges and the markdown report.
// Every target range here is a PROPOSAL. None of them has been confirmed by the user.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace BeyondSight.Sim
{
    public static class Summary
    {
        public static string Header() =>
            "set,strategy,runs,wins,winRate,timeouts,wavesClearedMean,coreEndMin,coreEndP25,coreEndMedian,coreEndP75,coreEndMax," +
            "winDurationMeanS,killShareBolt,killSharePiercer,killShareFrost,killShareOther,leaksMean,leakLMean,leakMMean,leakRMean," +
            "guardDamageMean,guardsDestroyedMean,guardsPlacedMean,redirectsMean,riftActivationsMean,affordGuardAfterW1," +
            "crystalsAfterW1Mean,crystalsAfterW2Mean,crystalsAfterW3Mean,crystalsAfterW4Mean," +
            "coreAtW1StartMean,coreAtW2StartMean,coreAtW3StartMean,coreAtW4StartMean," +
            "W1DurationS,W2DurationS,W3DurationS,W4DurationS,W1LeaksMean,W2LeaksMean,W3LeaksMean,W4LeaksMean," +
            "W1GuardDamage,W2GuardDamage,W3GuardDamage,W4GuardDamage";

        public static IEnumerable<string> Rows(List<SimResult> all)
        {
            foreach (var grp in all.GroupBy(r => r.Set + "|" + r.Strategy).OrderBy(g => g.Key))
            {
                var rows = grp.ToList();
                SimResult f = rows[0];
                // Concat, not Csv.Row(set, strategy, summary): the params would take the array as one cell.
                yield return Csv.Row(new object[] { f.Set, f.Strategy }.Concat(Stats.Summary(rows)).ToArray());
            }
        }
    }

    public static class Stats
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        public const int CheapestGuard = 35;

        public static double WinRate(List<SimResult> rows) => rows.Count == 0 ? double.NaN : (double)rows.Count(r => r.Result == "Victory") / rows.Count;

        public static double Quantile(IReadOnlyList<int> sorted, double q)
        {
            if (sorted.Count == 0) return double.NaN;
            double pos = (sorted.Count - 1) * q;
            int lo = (int)Math.Floor(pos), hi = (int)Math.Ceiling(pos);
            return sorted[lo] + (sorted[hi] - sorted[lo]) * (pos - lo);
        }

        static string P(double d) => double.IsNaN(d) ? "" : d.ToString("0.0000", Inv);
        static string N(double d) => double.IsNaN(d) ? "" : d.ToString("0.##", Inv);

        static double[] Shares(List<SimResult> rows)
        {
            double kb = rows.Sum(r => r.KillsByGuard[0]), kp = rows.Sum(r => r.KillsByGuard[1]),
                   kf = rows.Sum(r => r.KillsByGuard[2]), ko = rows.Sum(r => r.KillsOther), t = kb + kp + kf + ko;
            return t <= 0 ? new[] { double.NaN, double.NaN, double.NaN, double.NaN } : new[] { kb / t, kp / t, kf / t, ko / t };
        }

        /// <summary>Mean over the runs that reached the end of wave w (NaN when none did).</summary>
        public static double WaveEndMean(List<SimResult> rows, int w, Func<SimResult, double> pick)
        {
            var x = rows.Where(r => r.WaveEndT[w] > 0f).Select(pick).ToArray();
            return x.Length == 0 ? double.NaN : x.Average();
        }

        public static double WaveStartMean(List<SimResult> rows, int w, Func<SimResult, double> pick)
        {
            var x = rows.Where(r => r.WaveStartT[w] > 0f).Select(pick).ToArray();
            return x.Length == 0 ? double.NaN : x.Average();
        }

        /// <summary>Share of runs that reached the end of wave 1 holding enough crystals for the cheapest guard.</summary>
        public static double AffordAfterWave1(List<SimResult> rows)
        {
            var x = rows.Where(r => r.WaveEndT[1] > 0f).ToArray();
            return x.Length == 0 ? double.NaN : (double)x.Count(r => r.CrystalWaveEnd[1] >= CheapestGuard) / x.Length;
        }

        public static object[] Summary(List<SimResult> rows)
        {
            SimResult f = rows[0];
            int n = rows.Count;
            var core = rows.Select(r => r.CoreEnd).OrderBy(x => x).ToArray();
            var winT = rows.Where(r => r.Result == "Victory").Select(r => (double)r.EndTime).ToArray();
            double[] sh = Shares(rows);
            int W = SimResult.W;
            var cells = new List<object>
            {
                n, rows.Count(r => r.Result == "Victory"), P(WinRate(rows)), rows.Count(r => r.Timeout), N(rows.Average(r => r.WavesCleared)),
                core[0], (int)Math.Round(Quantile(core, 0.25)), (int)Math.Round(Quantile(core, 0.50)), (int)Math.Round(Quantile(core, 0.75)), core[core.Length - 1],
                winT.Length == 0 ? "" : (object)N(winT.Average()),
                P(sh[0]), P(sh[1]), P(sh[2]), P(sh[3]),
                N(rows.Average(r => r.Leaks)), N(rows.Average(r => r.LeaksByLane[0])), N(rows.Average(r => r.LeaksByLane[1])), N(rows.Average(r => r.LeaksByLane[2])),
                N(rows.Average(r => r.GuardDamageTaken)), N(rows.Average(r => r.GuardsDestroyed)), N(rows.Average(r => r.GuardsPlaced)),
                N(rows.Average(r => r.Redirects)), N(rows.Average(r => r.Activations)), P(AffordAfterWave1(rows)),
            };
            for (int w = 1; w < W; w++) cells.Add(N(WaveEndMean(rows, w, r => r.CrystalWaveEnd[w])));
            for (int w = 1; w < W; w++) cells.Add(N(WaveStartMean(rows, w, r => r.CoreWaveStart[w])));
            for (int w = 1; w < W; w++) cells.Add(N(WaveEndMean(rows, w, r => r.WaveEndT[w] - r.WaveStartT[w])));
            for (int w = 1; w < W; w++) cells.Add(N(WaveStartMean(rows, w, r => r.WaveLeaks[w])));
            for (int w = 1; w < W; w++) cells.Add(N(WaveEndMean(rows, w, r => r.WaveGuardDamage[w])));
            return cells.ToArray();
        }
    }

    public static class Curve
    {
        public static string Header() => "set,strategy,tS,n,crystalsMean,crystalsP10,crystalsP90,coreMean,enemiesAliveMean";

        public static IEnumerable<string> Rows(List<SimResult> all)
        {
            foreach (var grp in all.GroupBy(r => r.Set + "|" + r.Strategy).OrderBy(g => g.Key))
            {
                SimResult f = grp.First();
                var samples = grp.SelectMany(r => r.Series).GroupBy(s => s.t).OrderBy(g => g.Key);
                foreach (var g in samples)
                {
                    if (g.Key > 240f && g.Key % 10f > 0.01f) continue;       // 1 s resolution to 240 s, then every 10 s
                    var c = g.Select(s => (double)s.crystals).OrderBy(x => x).ToArray();
                    yield return Csv.Row(f.Set, f.Strategy, (int)g.Key, g.Count(), N(c.Average()), N(Stats.Quantile(c.Select(x => (int)x).ToArray(), 0.10)),
                        N(Stats.Quantile(c.Select(x => (int)x).ToArray(), 0.90)), N(g.Average(s => s.core)), N(g.Average(s => s.alive)));
                }
            }
        }

        static string N(double d) => double.IsNaN(d) ? "" : d.ToString("0.##", CultureInfo.InvariantCulture);
    }

    public static class Targets
    {
        static readonly string[] Mixed = { "even", "mixed", "balanced", "even_rift" };
        static readonly string[] Single = { "only_bolt", "only_piercer", "only_frost" };

        public static string Header() => "set,target,metric,value,withinRange,definition";

        public static IEnumerable<string> Rows(List<SimResult> all)
        {
            foreach (var set in all.Select(r => r.Set).Distinct())
            {
                var rows = all.Where(r => r.Set == set).ToList();
                List<SimResult> Of(string s) => rows.Where(r => r.Strategy == s).ToList();
                double Win(string s) => Stats.WinRate(Of(s));
                string Val(double d) => double.IsNaN(d) ? "n/a" : d.ToString("0.0%", CultureInfo.InvariantCulture);

                double balanced = Win("balanced");
                yield return Csv.Row(set, "T1", "balanced win rate", Val(balanced), !double.IsNaN(balanced) && balanced >= 0.70 && balanced <= 0.85 ? 1 : 0,
                    "sensible build + rift use wins 70%-85% [PROPOSAL]");
                double none = Win("nodeploy");
                yield return Csv.Row(set, "T2", "nodeploy win rate", Val(none), none == 0 ? 1 : 0, "no guard placed always loses [PROPOSAL]");

                string bestSingleName = Single.OrderBy(s => Win(s)).Last();
                string bestMixedName = Mixed.OrderBy(s => Win(s)).Last();
                double bestSingle = Win(bestSingleName), bestMixed = Win(bestMixedName);
                yield return Csv.Row(set, "T3", "best single-guard win rate (" + bestSingleName + ")", Val(bestSingle),
                    !double.IsNaN(bestSingle) && bestMixed - bestSingle >= 0.15 ? 1 : 0, "single-guard builds lose at least 15 points to the best mixed build [PROPOSAL]");
                yield return Csv.Row(set, "T3", "best mixed win rate (" + bestMixedName + ")", Val(bestMixed), "", "compared against the single-guard builds");

                foreach (var s in Mixed)
                {
                    var sh = Of(s);
                    double kb = sh.Sum(r => r.KillsByGuard[0]), kp = sh.Sum(r => r.KillsByGuard[1]), kf = sh.Sum(r => r.KillsByGuard[2]),
                           ko = sh.Sum(r => r.KillsOther), t = kb + kp + kf + ko;
                    double top = t <= 0 ? double.NaN : new[] { kb, kp, kf }.Max() / t;
                    yield return Csv.Row(set, "T4", "largest guard kill share, " + s, Val(top), !double.IsNaN(top) && top <= 0.60 ? 1 : 0,
                        "no guard type makes more than 60% of the kills in a mixed build [PROPOSAL]");
                }

                double afford = Stats.AffordAfterWave1(Of("balanced"));
                yield return Csv.Row(set, "T5", "balanced: can afford a guard after wave 1", Val(afford), !double.IsNaN(afford) && afford >= 0.80 ? 1 : 0,
                    "at least 80% of runs end wave 1 with crystals for the cheapest guard (35) [PROPOSAL]");
            }
        }
    }

    public static class Report
    {
        public static string Markdown(List<SimResult> all, object opt)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("# Balance simulation report");
            sb.AppendLine();
            sb.AppendLine("Label: **[SIM]**. Headless scripted runs on the pure C# rules core. Not Player runs, not human play.");
            sb.AppendLine("Generated " + DateTime.UtcNow.ToString("O") + " by BeyondSight.Sim " + Program.Version + ".");
            sb.AppendLine("dt = " + Runner.Dt.ToString(CultureInfo.InvariantCulture) + " s. Kill share, leaks and wave times are read from the rules' event log.");
            sb.AppendLine();
            foreach (var set in all.Select(r => r.Set).Distinct())
            {
                sb.AppendLine("## Number set: " + set).AppendLine();
                sb.AppendLine("| strategy | runs | win rate | core at end: median (p25-p75) | waves cleared | leaks L / M / R | kill share bolt / piercer / frost | guard damage taken | rift redirects | afford guard after wave 1 |");
                sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|");
                foreach (var grp in all.Where(r => r.Set == set).GroupBy(r => r.Strategy).OrderBy(g => Stats.WinRate(g.ToList())).ThenBy(g => g.Key))
                {
                    var c = Stats.Summary(grp.ToList());
                    sb.AppendLine("| " + grp.Key + " | " + c[0] + " | " + Pct(c[2]) + " | " + c[7] + " (" + c[6] + "-" + c[8] + ") | " + c[4] +
                                   " | " + c[16] + " / " + c[17] + " / " + c[18] + " | " + Pct(c[11]) + " / " + Pct(c[12]) + " / " + Pct(c[13]) +
                                   " | " + c[19] + " | " + c[22] + " | " + Pct(c[24]) + " |");
                }
                sb.AppendLine();
            }
            sb.AppendLine("## Target ranges (all PROPOSAL, none confirmed by the user)").AppendLine();
            sb.AppendLine("| set | target | metric | value | within range | definition |");
            sb.AppendLine("|---|---|---|---|---|---|");
            foreach (var row in Targets.Rows(all))
            {
                var cells = Split(row);
                sb.AppendLine("| " + cells[0] + " | " + cells[1] + " | " + cells[2] + " | " + cells[3] + " | " + (cells[4] == "1" ? "yes" : cells[4] == "0" ? "no" : "-") + " | " + cells[5] + " |");
            }
            sb.AppendLine();
            sb.AppendLine("## How to read it").AppendLine();
            sb.AppendLine("- `nodeploy` places nothing. `random` picks a random guard and slot each prep and gives up for that prep if the pick is too expensive.");
            sb.AppendLine("- `even` fills the six slots bolt / piercer / frost / bolt / piercer / frost. `mixed` puts frost and bolt in front (slots 2 and 3) and piercers behind. `inner` puts the two piercers on the inner slots 1 and 5 first.");
            sb.AppendLine("- `lane_X` is the `even` build with lane X's two slots filled first. `only_<guard>` builds one guard type only.");
            sb.AppendLine("- Rift: `greedy` keeps the first permitted pair (L1 > M2) open whenever the rules allow; `best` opens the permitted pair whose entry has at least two enemies walking up to it.");
            sb.AppendLine("- `balanced` = `mixed` build + `best` rift. Upgrades are off in every run (they cannot be chosen yet). The Boss is off.");
            sb.AppendLine("- Leaks are enemies that reached the core, counted on the lane they were on at that moment. Guard kill share attributes a kill to the guard type of its last direct hit.");
            sb.AppendLine("- Crystal figures after a wave are means over the runs that reached the end of that wave.");
            return sb.ToString();
        }

        static string Pct(object o) => string.IsNullOrEmpty(Convert.ToString(o)) ? "-" : (double.Parse(Convert.ToString(o), CultureInfo.InvariantCulture)).ToString("0.0%", CultureInfo.InvariantCulture);

        // splits a CSV row produced by Csv.Row (no embedded newlines)
        static List<string> Split(string row)
        {
            var cells = new List<string>();
            var cur = new System.Text.StringBuilder();
            bool quoted = false;
            for (int i = 0; i < row.Length; i++)
            {
                char ch = row[i];
                if (quoted)
                {
                    if (ch == '"' && i + 1 < row.Length && row[i + 1] == '"') { cur.Append('"'); i++; }
                    else if (ch == '"') quoted = false;
                    else cur.Append(ch);
                }
                else if (ch == '"') quoted = true;
                else if (ch == ',') { cells.Add(cur.ToString()); cur.Clear(); }
                else cur.Append(ch);
            }
            cells.Add(cur.ToString());
            return cells;
        }
    }
}
