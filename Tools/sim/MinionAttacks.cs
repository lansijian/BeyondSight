// Minion attacks on guards: who begins an attack, whose lands, and what it costs the player.
//
// Answers "the spearman never throws" with numbers instead of a guess: for each number set and build, how many
// attacks each enemy type began per run, how many landed, how much guard damage came from each, and what the
// player's result looks like. [SIM] evidence only: headless scripted runs, not Player runs and not human play.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BeyondSight.Core.Rules;

namespace BeyondSight.Sim
{
    public static class MinionAttacks
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static readonly string[] Kind = { "runner", "armored", "spearman", "other" };

        static string N(double d) => double.IsNaN(d) ? "" : d.ToString("0.##", Inv);

        public static string Header()
        {
            var cells = new List<string> { "set", "strategy", "runs", "winRate", "coreEndMedian", "coreEndMean", "guardsDestroyedMean", "guardDamageTakenMean" };
            for (int t = 0; t < 3; t++) cells.Add("spawned" + Cap(Kind[t]) + "Mean");
            for (int t = 0; t < 3; t++) cells.Add("attacks" + Cap(Kind[t]) + "PerRun");
            for (int t = 0; t < 3; t++) cells.Add("attacks" + Cap(Kind[t]) + "PerUnit");
            for (int t = 0; t < 3; t++) cells.Add("guardHits" + Cap(Kind[t]) + "PerRun");
            for (int t = 0; t < 3; t++) cells.Add("guardDamage" + Cap(Kind[t]) + "PerRun");
            return string.Join(",", cells);
        }

        public static IEnumerable<string> Rows(List<SimResult> all)
        {
            foreach (var g in all.GroupBy(r => r.Set + "|" + r.Strategy).OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                var rows = g.ToList();
                int n = rows.Count;
                var core = rows.Select(r => r.CoreEnd).OrderBy(x => x).ToArray();
                var cells = new List<object>
                {
                    rows[0].Set, rows[0].Strategy, n, Stats.WinRate(rows).ToString("0.0000", Inv), Stats.Quantile(core, 0.5), N(rows.Average(r => r.CoreEnd)),
                    N(rows.Average(r => r.GuardsDestroyed)), N(rows.Average(r => r.GuardDamageTaken)),
                };
                for (int t = 0; t < 3; t++) { int k = t; cells.Add(N(rows.Sum(r => r.SpawnedByEnemy[k]) / (double)n)); }
                for (int t = 0; t < 3; t++) { int k = t; cells.Add(N(rows.Sum(r => r.AttacksByEnemy[k]) / (double)n)); }
                for (int t = 0; t < 3; t++)
                {
                    int k = t;
                    double spawned = rows.Sum(r => r.SpawnedByEnemy[k]);
                    cells.Add(spawned > 0 ? N(rows.Sum(r => r.AttacksByEnemy[k]) / spawned) : "");
                }
                for (int t = 0; t < 3; t++) { int k = t; cells.Add(N(rows.Sum(r => r.GuardHitsByEnemy[k]) / (double)n)); }
                for (int t = 0; t < 3; t++) { int k = t; cells.Add(N(rows.Sum(r => r.GuardDmgByEnemy[k]) / (double)n)); }
                yield return Csv.Row(cells.ToArray());
            }
        }

        public static string Markdown(List<SimResult> all)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("## Minion attacks on guards (who attacks, who lands, what it costs)").AppendLine();
            sb.AppendLine("Label: **[SIM]**. Per run: attacks each enemy type began against a guard, hits that landed, guard damage dealt. Attacks per unit divides the attacks of a type by how many of it were spawned. A guard has " + new RulesConfig().guardMaxHp + " life (before the difficulty scaling).").AppendLine();
            sb.AppendLine("| number set | build | core at end (mean) | guards lost | guard damage taken | spearman: attacks per run / per spearman | hits landed per run: runner / armoured / spearman | guard damage per run: runner / armoured / spearman |");
            sb.AppendLine("|---|---|---|---|---|---|---|---|");
            foreach (var line in Rows(all))
            {
                var c = Split(line);
                sb.AppendLine("| " + c[0] + " | " + c[1] + " | " + c[5] + " | " + c[6] + " | " + c[7] + " | " + c[12] + " / " + c[15] + " | " + c[16] + " / " + c[17] + " / " + c[18] + " | " + c[19] + " / " + c[20] + " / " + c[21] + " |");
            }
            return sb.ToString() + Environment.NewLine;
        }

        static string Cap(string s) => char.ToUpperInvariant(s[0]) + s.Substring(1);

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
