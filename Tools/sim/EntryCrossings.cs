// Entry crossings (2026-11-26): on its own lane, does a unit ever reach the first rift gate (L1, M1, R1)?
// A link can only carry what walks through its entry, so this says how much a rift policy could ever have to work
// with. Per run, by spawn lane and enemy type, from what Runner followed tick by tick.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using BeyondSight.Core.Rules;

namespace BeyondSight.Sim
{
    public static class EntryCrossings
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static readonly string[] LaneName = { "L", "M", "R" };
        static readonly string[] GateName = { "L1", "M1", "R1" };
        static readonly string[] Kind = { "runner", "armored", "spearman" };

        static string N(double d) => double.IsNaN(d) ? "" : d.ToString("0.##", Inv);

        public static string Header()
        {
            var cells = new List<string> { "set", "strategy", "lane", "gate", "runs", "spawnedPerRun", "reachedGatePerRun", "reachedShare" };
            for (int t = 0; t < 3; t++) cells.Add("reached" + Cap(Kind[t]) + "PerRun");
            for (int w = 1; w < SimResult.W; w++) cells.Add("reachedInWave" + w + "PerRun");
            cells.Add("stoppedBeforeGatePerRun");
            cells.Add("diedBeforeGatePerRun");
            cells.Add("meanFirstStopS");
            return string.Join(",", cells);
        }

        public static IEnumerable<string> Rows(List<SimResult> all)
        {
            foreach (var g in all.GroupBy(r => r.Set + "|" + r.Strategy).OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                var rows = g.ToList();
                int n = rows.Count;
                for (int lane = 0; lane < 3; lane++)
                {
                    int l = lane;
                    int spawned = rows.Sum(r => Sum(r.SpawnedOnLane, l));
                    int reached = rows.Sum(r => Sum(r.ReachedGate, l));
                    int stopped = rows.Sum(r => Sum(r.StoppedBeforeGate, l));
                    int died = rows.Sum(r => Sum(r.DiedBeforeGate, l));
                    var cells = new List<string>
                    {
                        rows[0].Set, rows[0].Strategy, LaneName[l], GateName[l], n.ToString(Inv),
                        N(spawned / (double)n), N(reached / (double)n), spawned > 0 ? N(reached / (double)spawned) : "",
                    };
                    for (int t = 0; t < 3; t++) cells.Add(N(rows.Sum(r => r.ReachedGate[l, t]) / (double)n));
                    for (int w = 1; w < SimResult.W; w++) cells.Add(N(rows.Sum(r => r.ReachedInWave[l, w]) / (double)n));
                    cells.Add(N(stopped / (double)n));
                    cells.Add(N(died / (double)n));
                    if (l == 0)
                    {
                        double sum = rows.Sum(r => r.FirstStopSum);
                        int count = rows.Sum(r => r.FirstStopN);
                        cells.Add(count > 0 ? N(sum / count) : "");
                    }
                    else cells.Add("");
                    yield return string.Join(",", cells);
                }
            }
        }

        static int Sum(int[,] table, int lane)
        {
            int s = 0;
            for (int t = 0; t < 3; t++) s += table[lane, t];
            return s;
        }

        public static string Markdown(List<SimResult> all)
        {
            var sb = new StringBuilder();
            sb.AppendLine("## Entry crossings: who ever walks through a rift gate").AppendLine();
            sb.AppendLine("Label: **[SIM]**. Each unit is followed on the lane it was spawned on. \"Reached\" = it got to the first gate of that lane (L1 at s=5.1, M1 at s=2.6, R1 at s=5.1), walking or carried off by a link. \"Stopped before\" = it had begun an attack on a guard before the gate and never got past it. \"Died before\" = it never charged and never got past it. Per run.").AppendLine();
            sb.AppendLine("| number set | build | lane | spawned | reached the gate | share | reached in wave 1 / 2 / 3 / 4 | stopped before | died before | where the first stop is (mean s) |");
            sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|");
            foreach (var line in Rows(all))
            {
                var c = Split(line);
                sb.AppendLine("| " + c[0] + " | " + c[1] + " | " + c[2] + " | " + c[5] + " | " + c[6] + " | " + (c[7] == "" ? "" : Math.Round(100 * double.Parse(c[7], Inv), 1) + "%") +
                              " | " + c[11] + " / " + c[12] + " / " + c[13] + " / " + c[14] + " | " + c[15] + " | " + c[16] + " | " + c[17] + " |");
            }
            return sb.ToString() + Environment.NewLine;
        }

        static string Cap(string s) => char.ToUpperInvariant(s[0]) + s.Substring(1);

        // splits a CSV row produced here (no embedded newlines)
        static List<string> Split(string row)
        {
            var cells = new List<string>();
            var cur = new StringBuilder();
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
