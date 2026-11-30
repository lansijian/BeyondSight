// Headless balance simulator for the BeyondSight rules core.
//
//   Tools\sim\run.ps1 -Mode runs   -Out Balance01 [-Sets runtime,gdd,defaults] [-Strategies all] [-Seeds 200]
//   Tools\sim\run.ps1 -Mode loghash -Seeds 50          (before/after equivalence of two rules-core builds)
//   Tools\sim\run.ps1 -Mode config  -Out Balance01     (the number sets as actually applied)
//
// It drives GameState the way a player adapter does: commands in, Tick(dt), and it only reads state and the
// event log. No UnityEngine. It compares number sets and scripted strategies; it is not a playtest and it
// says nothing about how the game feels to a person.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using BeyondSight.Core.Rules;

namespace BeyondSight.Sim
{
    public static class Program
    {
        public const string Version = "2026-11-26.2";     // .2: entry crossings (who ever walks through a rift gate); .1: minion attacks on guards; .2 of 11-25: rift study

        public static int Main(string[] args)
        {
            var opt = new Options(args);
            try
            {
                switch (opt.Mode)
                {
                    case "runs": Runs(opt); break;
                    case "loghash": LogHash(opt); break;
                    case "config": Config(opt); break;
                    case "trace": Trace(opt); break;
                    default:
                        Console.WriteLine("modes: runs | loghash | config | trace");
                        return 2;
                }
                return 0;
            }
            catch (AggregateException ae)
            {
                // a failure inside Parallel.For is wrapped; print the real exceptions, not the wrapper's stack
                foreach (var e in ae.InnerExceptions.Take(3)) Console.WriteLine("SIM FAILED: " + Describe(e));
                return 1;
            }
            catch (Exception e)
            {
                Console.WriteLine("SIM FAILED: " + Describe(e));
                return 1;
            }
        }

        // The exception with the first frames of its stack: where it happened, not only what it was.
        static string Describe(Exception e)
        {
            var frames = (e.StackTrace ?? "").Split('\n').Take(6).Select(l => l.Trim()).ToArray();
            return e.GetType().Name + ": " + e.Message + "\n   " + string.Join("\n   ", frames);
        }

        sealed class Options
        {
            public string Mode = "runs", Out = "", Sets = "runtime,gdd,defaults", Strategies = "all", Git = "";
            public int Seeds = 200;
            public float MaxSeconds = 900f;

            public Options(string[] args)
            {
                for (int i = 0; i < args.Length - 1; i++)
                {
                    string k = args[i].TrimStart('-'), v = args[i + 1];
                    switch (k)
                    {
                        case "mode": Mode = v; break;
                        case "out": Out = v; break;
                        case "sets": Sets = v; break;
                        case "strategies": Strategies = v; break;
                        case "git": Git = v; break;
                        case "seeds": Seeds = int.Parse(v, CultureInfo.InvariantCulture); break;
                        case "maxSeconds": MaxSeconds = float.Parse(v, CultureInfo.InvariantCulture); break;
                    }
                }
            }
        }

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static string F(double d) => d.ToString("0.####", Inv);

        // ------------------------------------------------------------------ runs

        static void Runs(Options opt)
        {
            if (string.IsNullOrEmpty(opt.Out)) throw new ArgumentException("-out <folder> is required for -mode runs");
            Directory.CreateDirectory(opt.Out);
            string summaryPath = Path.Combine(opt.Out, "summary.csv");
            if (File.Exists(summaryPath)) throw new IOException("write-once: " + summaryPath + " exists, use a new -out folder");

            string[] sets = opt.Sets.Split(',');
            string[] strategies = Strategies.Names(opt.Strategies);
            int seeds = opt.Seeds;
            var po = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1) };
            var all = new List<SimResult>();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int replayed = 0;                                   // runs that threw inside the parallel loop and were played again
            // One short run first, so a failure in the setup code shows up alone, before the parallel loop.
            Runner.Play("runtime", "nodeploy", 0, 2f);
            foreach (var set in sets)
            {
                foreach (var strat in strategies)
                {
                    var rows = new SimResult[seeds];
                    Parallel.For(1, seeds + 1, po, seed =>
                    {
                        try { rows[seed - 1] = Runner.Play(set, strat, seed, opt.MaxSeconds); }
                        catch (Exception)
                        {
                            // Seen once (2026-11-26, about 40,000 runs into a batch): an ArrayTypeMismatchException
                            // from inside the loop, which did not come back when the same set was played again.
                            // A run is a pure function of (set, strategy, seed), so it is played once more. Should it
                            // fail a second time the exception is real: it leaves the loop and is printed with its stack.
                            System.Threading.Interlocked.Increment(ref replayed);
                            rows[seed - 1] = Runner.Play(set, strat, seed, opt.MaxSeconds);
                        }
                    });
                    all.AddRange(rows);
                }
                Console.WriteLine("done set " + set + ": " + strategies.Length + " strategies x " + seeds + " seeds, " + (int)clock.Elapsed.TotalSeconds + " s");
            }
            if (replayed > 0) Console.WriteLine(replayed + " run(s) threw inside the parallel loop and were played again (see meta.txt)");

            Csv.Write(Path.Combine(opt.Out, "runs.csv"), Runner.RunHeader(), all.Select(r => Runner.RunRow(r)));
            Csv.Write(Path.Combine(opt.Out, "waves.csv"), Runner.WaveHeader(), all.SelectMany(r => Runner.WaveRows(r)));
            Csv.Write(Path.Combine(opt.Out, "summary.csv"), Summary.Header(), Summary.Rows(all));
            Csv.Write(Path.Combine(opt.Out, "crystals_curve.csv"), Curve.Header(), Curve.Rows(all));
            Csv.Write(Path.Combine(opt.Out, "config_sets.csv"), NumberSets.Header(), sets.SelectMany(s => NumberSets.Dump(s)));
            Csv.Write(Path.Combine(opt.Out, "targets.csv"), Targets.Header(), Targets.Rows(all));
            // Rift study (2026-11-25): only the extra files that apply. pair_gain.csv is geometry, so it is written
            // even when no studied policy was run; the paired tables need runs to compare.
            Csv.Write(Path.Combine(opt.Out, "pair_gain.csv"), RiftStudy.GainHeader(), RiftStudy.GainRows(sets, strategies));
            var cells = RiftStudy.Cells(all);
            Csv.Write(Path.Combine(opt.Out, "rift_study.csv"), RiftStudy.Header(), RiftStudy.Rows(cells));
            Csv.Write(Path.Combine(opt.Out, "rift_pairs.csv"), RiftStudy.PairHeader(), RiftStudy.PairRows(cells));
            Csv.Write(Path.Combine(opt.Out, "minion_attacks.csv"), MinionAttacks.Header(), MinionAttacks.Rows(all));
            Csv.Write(Path.Combine(opt.Out, "entry_crossings.csv"), EntryCrossings.Header(), EntryCrossings.Rows(all).ToList());
            File.WriteAllText(Path.Combine(opt.Out, "report.md"), Report.Markdown(all, opt) + RiftStudy.Markdown(all) + MinionAttacks.Markdown(all) + EntryCrossings.Markdown(all), new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(opt.Out, "meta.txt"),
                "sim version: " + Version + "\nutc: " + DateTime.UtcNow.ToString("O") + "\n" + opt.Git + "\n" +
                "sets: " + opt.Sets + "\nstrategies: " + string.Join(",", strategies) + "\nseeds per cell: 1.." + seeds +
                "\ndt: " + F(Runner.Dt) + " s, max seconds per run: " + F(opt.MaxSeconds) + "\nwall seconds: " + (int)clock.Elapsed.TotalSeconds +
                "\nruns replayed after an exception inside the parallel loop: " + replayed +
                "\nlabel: [SIM] - headless scripted runs on the rules core, not Player runs and not human play",
                new UTF8Encoding(false));
            Console.WriteLine("wrote " + opt.Out + " (" + all.Count + " runs)");
        }

        // ------------------------------------------------------------------ loghash (equivalence of two rules-core builds)

        static void LogHash(Options opt)
        {
            string[] strategies = Strategies.Names(opt.Strategies);
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                for (int seed = 1; seed <= opt.Seeds; seed++)
                    foreach (var strat in strategies)
                    {
                        var r = Runner.Play("runtime", strat, seed, opt.MaxSeconds, true);   // the "runtime" set exists in every build
                        string text = r.LogText;
                        var hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-", "").Substring(0, 16);
                        Console.WriteLine(strat + " " + seed + " " + hash + " " + r.Result + " core=" + r.CoreEnd + " kills=" + r.Kills +
                                          " redirects=" + r.Redirects + " logEvents=" + r.LogEvents);
                    }
            }
        }

        // ------------------------------------------------------------------ trace (one run's whole event log)

        /// <summary>
        /// One run, its whole event log written to -out (an absolute path; write-once): to read why a run went as it
        /// did. -sets and -strategies each name one; -seeds is the seed.
        ///   Tools\sim\run.ps1 -Mode trace -Out C:\...\trace.txt -Sets "runtime+bossHp=900" -Strategies at.1p5p.sensible -Seeds 3
        /// </summary>
        static void Trace(Options opt)
        {
            if (string.IsNullOrEmpty(opt.Out)) throw new ArgumentException("-out <file> is required for -mode trace");
            if (File.Exists(opt.Out)) throw new IOException("write-once: " + opt.Out + " exists");
            string[] sets = opt.Sets.Split(','), strategies = opt.Strategies.Split(',');
            if (sets.Length != 1 || strategies.Length != 1) throw new ArgumentException("-mode trace takes one set and one strategy");
            var r = Runner.Play(sets[0], strategies[0], opt.Seeds, opt.MaxSeconds, true);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(opt.Out)));
            File.WriteAllText(opt.Out,
                "set=" + r.Set + " strategy=" + r.Strategy + " seed=" + r.Seed + " result=" + r.Result + " core=" + r.CoreEnd +
                " kills=" + r.Kills + " t=" + F(r.EndTime) + " bossFought=" + r.BossFought + " bossT=" + F(r.BossT) + " bossHpEnd=" + F(r.BossHpEnd) +
                " bossPhase=" + r.BossPhase + " bossCoreDamage=" + r.BossCoreDamage + " slamGuardHits=" + r.SlamGuardHits + " escortsRedirected=" + r.EscortsRedirected +
                " breakExit=" + r.BossBreakExit + "\n[label: SIM - headless scripted run on the rules core, not a Player run and not human play]\n" + r.LogText,
                new UTF8Encoding(false));
            Console.WriteLine("wrote " + opt.Out + " (" + r.LogEvents + " events)");
        }

        // ------------------------------------------------------------------ config

        static void Config(Options opt)
        {
            if (string.IsNullOrEmpty(opt.Out)) throw new ArgumentException("-out <folder> is required for -mode config");
            Directory.CreateDirectory(opt.Out);
            Csv.Write(Path.Combine(opt.Out, "config_sets.csv"), NumberSets.Header(), opt.Sets.Split(',').SelectMany(s => NumberSets.Dump(s)));
            Console.WriteLine("wrote " + Path.Combine(opt.Out, "config_sets.csv"));
        }
    }

    public static class Csv
    {
        public static string Q(object v)
        {
            string s = Convert.ToString(v, CultureInfo.InvariantCulture) ?? "";
            return s.IndexOf(',') >= 0 || s.IndexOf('"') >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        }

        public static void Write(string path, string header, IEnumerable<string> rows)
        {
            var sb = new StringBuilder();
            sb.Append(header).Append("\n");
            foreach (var r in rows) sb.Append(r).Append("\n");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }

        public static string Row(params object[] cells) => string.Join(",", cells.Select(c => Q(c)));
    }
}
