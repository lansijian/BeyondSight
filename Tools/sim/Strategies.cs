// Scripted strategies and the number sets they are played on. Everything here talks to GameState through
// GameCommands and reads public state only: no rule is changed and no number is decided in this file.
//
// A strategy = a deployment plan x a rift policy. The plans are deliberately simple and mechanical; they
// stand for "kinds of player", not for skilled play.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using BeyondSight.Core.Rules;

namespace BeyondSight.Sim
{
    public static class NumberSets
    {
        // Building a set moved into the rules core on 2026-11-26 (BeyondSight.Core.Rules.NumberSets), so that the
        // Player can play the same sets the simulator runs: -bsCandidate "runtime+start=90+bounty=0". The grammar
        // (runtime | defaults | gdd, then '+key=value') is documented there. What stays here is the table of a
        // set's values for the CSV. A copy of the rules core from before that date has no NumberSets.cs and cannot
        // be built against any more.
        public static RulesConfig Build(string spec) => BeyondSight.Core.Rules.NumberSets.Build(spec);

        public static string Header() => "set,path,value";

        /// <summary>The config as it is AFTER GameState applied the difficulty: the numbers a run really plays.</summary>
        public static IEnumerable<string> Dump(string set)
        {
            var cfg = Build(set);
            new GameState(cfg, 1, "config-" + set);                       // ApplyDifficulty mutates cfg in place
            foreach (var f in cfg.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance))
                foreach (var (path, value) in Walk(f.Name, f.GetValue(cfg)))
                    yield return Csv.Row(set, path, value);
        }

        static IEnumerable<(string path, object value)> Walk(string path, object v)
        {
            if (v == null) { yield return (path, "null"); yield break; }
            if (v is Array arr)
            {
                if (arr.Length == 0) { yield return (path, "empty"); yield break; }
                for (int i = 0; i < arr.Length; i++)
                    foreach (var t in Walk(path + "[" + i + "]", arr.GetValue(i))) yield return t;
                yield break;
            }
            Type t2 = v.GetType();
            if (t2.IsPrimitive || t2.IsEnum || v is string) { yield return (path, v); yield break; }
            foreach (var f in t2.GetFields(BindingFlags.Public | BindingFlags.Instance))
                foreach (var t in Walk(path + "." + f.Name, f.GetValue(v))) yield return t;
        }
    }

    public interface IPlan
    {
        /// <summary>Places one guard if the plan can; false when it is done for this prep.</summary>
        bool TryPlace(GameState s, Random rng);
    }

    public interface IRift
    {
        void Act(GameState s, Random rng);
    }

    public sealed class Strategy
    {
        public readonly string Name;
        readonly IPlan plan;
        readonly IRift rift;
        readonly int upgradePick;          // -1: never takes an upgrade; 0..: the card of that index in the offer
        readonly int[] wish;               // ".want.<id,id,...>": the first of these upgrades that is on offer, in that order

        public Strategy(string name, IPlan plan, IRift rift, int upgradePick = -1, int[] wish = null)
        {
            Name = name; this.plan = plan; this.rift = rift; this.upgradePick = upgradePick; this.wish = wish;
        }

        /// <summary>Called once per tick, before GameState.Tick.</summary>
        public void Act(GameState s, Random rng)
        {
            if (s.Result != RunResult.Running) return;
            if (s.Phase == RunPhase.Prep)
            {
                // Upgrades between waves (2026-11-27): the strategies whose name ends in "_up" or ".up" take a card
                // of the offer (the middle one, as the Player's scripted player does); those with ".want.<ids>" the
                // first wished-for card that is on offer; the others take none, so that a run with no upgrade stays
                // comparable with the studies of 9.39.
                if (s.UpgradeChoiceOpen)
                {
                    int take = 0, n = 0;
                    foreach (int id in s.UpgradeOffers) if (id > 0) n++;
                    if (wish != null)
                    {
                        foreach (int w in wish) if (Array.IndexOf(s.UpgradeOffers, w) >= 0) { take = w; break; }
                    }
                    else if (upgradePick >= 0 && n > 0)
                    {
                        int want = Math.Min(upgradePick, n - 1), k = 0;
                        foreach (int id in s.UpgradeOffers)
                            if (id > 0 && k++ == want) { take = id; break; }
                    }
                    if (take > 0) Strategies.Send(s, CommandType.ChooseUpgrade, take);
                }
                for (int i = 0; i < 8 && plan.TryPlace(s, rng); i++) { }
                Strategies.Send(s, CommandType.BeginWave);
            }
            else if (s.Phase == RunPhase.Wave)
            {
                // During the Boss's wave (2026-11-27) a guard its slam destroyed is placed again as soon as there are
                // the crystals for it: what a player who keeps some crystals for the fight does.
                if (s.BossBattle && s.Config.buildInWave) for (int i = 0; i < 2 && plan.TryPlace(s, rng); i++) { }
                rift.Act(s, rng);
            }
        }
    }

    public static class Strategies
    {
        static readonly (string name, string plan, string rift)[] Registry =
        {
            ("nodeploy",       "none",           "none"),     // no guard at all
            ("random",         "random",         "greedy"),   // careless player: random type, random slot
            ("random_norift",  "random",         "none"),
            ("even",           "even",           "none"),     // three guard types spread over all six slots
            ("even_rift",      "even",           "greedy"),   // same build, rift kept open when allowed
            ("even_rift_best", "even",           "best"),     // same build, rift opened where enemies approach
            ("mixed",          "mixed",          "none"),     // frost + bolt in front, piercers behind
            ("balanced",       "mixed",          "best"),     // "sensible build that uses the rift"
            ("lane_L",         "lane:L",         "none"),     // even build, but one lane's slots are filled first
            ("lane_M",         "lane:M",         "none"),
            ("lane_R",         "lane:R",         "none"),
            ("lane_L_rift",    "lane:L",         "greedy"),
            ("lane_M_rift",    "lane:M",         "greedy"),
            ("lane_R_rift",    "lane:R",         "greedy"),
            ("only_bolt",      "single:bolt",    "none"),     // single-guard builds
            ("only_piercer",   "single:piercer", "none"),
            ("only_frost",     "single:frost",   "none"),
            ("only_bolt_rift", "single:bolt",    "greedy"),
            // Rift study (2026-11-25 23:50): the same four builds under every rift policy, so that the policies can be
            // compared seed by seed on identical spawn sequences.  none = never;  greedy = "blind": the first permitted
            // pair whenever the rules allow (the Player's scripted player);  best = entry with most enemies approaching;
            //  sensible = pair with the largest fire gain for the enemies walking up to it;  wrong = most negative.
            ("mixed_blind",     "mixed",          "greedy"),
            ("mixed_sensible",  "mixed",          "sensible"),
            ("mixed_sensible2", "mixed",          "sensible2"),
            ("mixed_wrong",     "mixed",          "wrong"),
            ("even_sensible",   "even",           "sensible"),
            ("even_sensible2",  "even",           "sensible2"),
            ("even_wrong",      "even",           "wrong"),
            ("lane_M_best",     "lane:M",         "best"),
            ("lane_M_sensible", "lane:M",         "sensible"),
            ("lane_M_wrong",    "lane:M",         "wrong"),
            ("inner",           "inner",          "none"),     // piercers on the two inner slots first: the exits L2 / R2
            ("inner_blind",     "inner",          "greedy"),   // sit inside their range, the centre lane's end does not
            ("inner_best",      "inner",          "best"),
            ("inner_sensible",  "inner",          "sensible"),
            ("inner_sensible2", "inner",          "sensible2"),
            ("inner_wrong",     "inner",          "wrong"),
            // Builds designed around the exits (2026-11-26). L2 and R2 sit inside the inner slots' range; M2 sits inside
            // slot 5's range only while it holds a piercer. "gates" arms both inner slots and both lane fronts and fills
            // the centre front last, so early on the centre lane has no fire of its own in front. "gatesonly" never
            // fills the centre front: there the rift is the centre lane's defence.
            ("gates",             "gates",     "none"),
            ("gates_blind",       "gates",     "greedy"),
            ("gates_best",        "gates",     "best"),
            ("gates_sensible",    "gates",     "sensible"),
            ("gates_sensible2",   "gates",     "sensible2"),
            ("gates_wrong",       "gates",     "wrong"),
            ("gatesonly",         "gatesonly", "none"),
            ("gatesonly_blind",   "gatesonly", "greedy"),
            ("gatesonly_best",    "gatesonly", "best"),
            ("gatesonly_sensible", "gatesonly", "sensible"),
            ("gatesonly_wrong",   "gatesonly", "wrong"),
            // 2026-11-27, the last line: the same "gates" build with one more guard on the slot in front of the core
            // (slot 6, where the battlefield has one; skipped where it has not). The rift policies as above.
            ("center_p",            "center:piercer", "none"),
            ("center_p_blind",      "center:piercer", "greedy"),
            ("center_p_sensible",   "center:piercer", "sensible"),
            ("center_p_wrong",      "center:piercer", "wrong"),
            ("center_b",            "center:bolt",    "none"),
            ("center_b_blind",      "center:bolt",    "greedy"),
            ("center_b_sensible",   "center:bolt",    "sensible"),
            ("center_b_wrong",      "center:bolt",    "wrong"),
            ("center_f",            "center:frost",   "none"),
            ("center_f_sensible",   "center:frost",   "sensible"),
            ("center_f_wrong",      "center:frost",   "wrong"),
        };

        public static string[] Names(string which) =>
            which == "all" ? Registry.Select(e => e.name).ToArray() : which.Split(',');

        public static string AllNames => string.Join(",", Registry.Select(e => e.name));

        /// <summary>The build and the rift policy behind a strategy name (null when there is none).</summary>
        public static (string name, string plan, string rift)? Entry(string name)
        {
            foreach (var e in Registry)
                if (e.name == name) return e;
            return null;
        }

        /// <summary>A strategy name without what it does with the upgrades on offer (".want.…", "_up", ".up").</summary>
        public static string BaseName(string name)
        {
            int dot = name.LastIndexOf(".want.", StringComparison.Ordinal);
            if (dot >= 0) name = name.Substring(0, dot);
            if (name.EndsWith("_up", StringComparison.Ordinal) || name.EndsWith(".up", StringComparison.Ordinal))
                name = name.Substring(0, name.Length - 3);
            return name;
        }

        public static Strategy Get(string name)
        {
            // A name that ends in ".want.<id,id,...>" takes the first of those upgrades that is on offer (a study of
            // what one card is worth); one that ends in "_up" (".up" on a written-out build) the middle card of
            // every offer; the name without either takes none.
            int[] wish = null;
            int dot = name.LastIndexOf(".want.", StringComparison.Ordinal);
            if (dot >= 0)
            {
                wish = Array.ConvertAll(name.Substring(dot + 6).Split(','), int.Parse);
                name = name.Substring(0, dot);
            }
            int up = -1;
            if (name.EndsWith("_up", StringComparison.Ordinal) || name.EndsWith(".up", StringComparison.Ordinal))
            {
                up = 1;
                name = name.Substring(0, name.Length - 3);
            }
            if (name.StartsWith("at.", StringComparison.Ordinal))
            {
                string[] part = name.Split('.');
                return new Strategy(name, Plan("at:" + part[1]), Rift(part.Length > 2 ? part[2] : "none"), up, wish);
            }
            foreach (var (n, plan, rift) in Registry)
                if (n == name) return new Strategy(name, Plan(plan), Rift(rift), up, wish);
            throw new ArgumentException("unknown strategy '" + name + "'. Known: " + AllNames + ", at.<placements>[.<rift policy>], and any of them with _up or .want.<ids>");
        }

        static readonly string[] GuardIds = { "bolt", "piercer", "frost" };

        static (string guard, int slot)[] AtSpec(string spec)
        {
            const string letters = "bpf";
            var list = new List<(string, int)>();
            if (spec.Length % 2 != 0) throw new ArgumentException("placements '" + spec + "': a digit and a letter a pair");
            for (int i = 0; i < spec.Length; i += 2)
            {
                int slot = spec[i] - '0', t = letters.IndexOf(spec[i + 1]);
                if (slot < 0 || slot > 9 || t < 0) throw new ArgumentException("placements '" + spec + "': a slot digit, then b, p or f");
                list.Add((GuardIds[t], slot));
            }
            if (list.Count == 0) throw new ArgumentException("placements '" + spec + "' are empty");
            return list.ToArray();
        }

        public static bool Send(GameState s, CommandType t, int a = 0) =>
            s.ApplyCommand(CommandFactory.Create(t, s.RunId, s.PhaseSerial, a));

        // Slot pairs: L = 0 and 1, M = 2 and 3, R = 4 and 5 (same pairing the rules use for guided shots).
        static readonly (string guard, int slot)[] Even = { ("bolt", 0), ("piercer", 1), ("frost", 2), ("bolt", 3), ("piercer", 4), ("frost", 5) };
        static readonly (string guard, int slot)[] Mixed = { ("frost", 2), ("bolt", 3), ("piercer", 0), ("piercer", 4), ("bolt", 1), ("piercer", 5) };
        static readonly (string guard, int slot)[] Inner = { ("piercer", 1), ("piercer", 5), ("bolt", 2), ("bolt", 3), ("frost", 0), ("frost", 4) };
        static readonly (string guard, int slot)[] Gates = { ("piercer", 1), ("piercer", 5), ("bolt", 0), ("bolt", 4), ("bolt", 2), ("bolt", 3) };
        static readonly (string guard, int slot)[] GatesOnly = { ("piercer", 1), ("piercer", 5), ("bolt", 0), ("bolt", 4) };

        static IPlan Plan(string spec)
        {
            string kind = spec.Split(':')[0], arg = spec.Contains(":") ? spec.Split(':')[1] : "";
            switch (kind)
            {
                case "none": return new NoDeploy();
                case "random": return new RandomPlan();
                case "even": return new FixedPlan(Even);
                case "mixed": return new FixedPlan(Mixed);
                case "inner": return new FixedPlan(Inner);
                case "gates": return new FixedPlan(Gates);
                case "gatesonly": return new FixedPlan(GatesOnly);
                case "center": return new FixedPlan(new[] { (arg, 6) }.Concat(Gates).ToArray());   // the slot before the core first
                case "at": return new FixedPlan(AtSpec(arg));                                       // written out slot by slot (Get)
                case "single": return new FixedPlan(Enumerable.Range(0, 6).Select(i => (arg, i)).ToArray());
                case "lane":
                    int first = arg == "L" ? 0 : arg == "M" ? 2 : 4;
                    var rotated = Even.OrderBy(e => e.slot == first || e.slot == first + 1 ? 0 : 1).ToArray();   // stable: keeps the order inside each group
                    return new FixedPlan(rotated);
                default: throw new ArgumentException("unknown plan " + spec);
            }
        }

        /// <summary>A fresh plan for a build spec, for tables that need the build's full deployment.</summary>
        public static IPlan PlanFor(string spec) => Plan(spec);

        static IRift Rift(string spec)
        {
            switch (spec)
            {
                case "random": return new RandomRift();
                case "none": return new NoRift();
                case "greedy": return new GreedyRift();
                case "best": return new BestPairRift();
                case "sensible": return new FireGainRift(true, 1);
                case "sensible0": return new FireGainRift(true, 1, false);   // the same, but blind to the Boss's escorts
                case "sensible2": return new FireGainRift(true, 2);
                case "wrong": return new FireGainRift(false, 1);
                default: throw new ArgumentException("unknown rift policy " + spec);
            }
        }
    }

    sealed class NoDeploy : IPlan
    {
        public bool TryPlace(GameState s, Random rng) => false;
    }

    /// <summary>Walks a fixed build order and places the first entry that is free and affordable.</summary>
    sealed class FixedPlan : IPlan
    {
        readonly (string guard, int slot)[] order;
        public FixedPlan((string guard, int slot)[] order) { this.order = order; }

        public bool TryPlace(GameState s, Random rng)
        {
            foreach (var (guard, slot) in order)
            {
                if (slot >= s.Guards.Length || s.Guards[slot] != null || !s.SlotUnlocked[slot]) continue;
                int type = s.Config.GuardIndex(guard);
                if (type < 0 || s.Crystals < s.Config.guards[type].cost) continue;
                return Strategies.Send(s, CommandType.SelectGuardType, type) &&
                       Strategies.Send(s, CommandType.PreviewPlacement, slot) &&
                       Strategies.Send(s, CommandType.ConfirmPlacement);
            }
            return false;
        }
    }

    sealed class RandomPlan : IPlan
    {
        public bool TryPlace(GameState s, Random rng)
        {
            var slots = new List<int>();
            for (int i = 0; i < s.Guards.Length; i++) if (s.Guards[i] == null && s.SlotUnlocked[i]) slots.Add(i);
            if (slots.Count == 0) return false;
            int type = rng.Next(s.Config.guards.Length);
            if (s.Crystals < s.Config.guards[type].cost) return false;     // gives up for this prep if the pick is too expensive
            int slot = slots[rng.Next(slots.Count)];
            return Strategies.Send(s, CommandType.SelectGuardType, type) &&
                   Strategies.Send(s, CommandType.PreviewPlacement, slot) &&
                   Strategies.Send(s, CommandType.ConfirmPlacement);
        }
    }

    static class RiftRules
    {
        public static bool Ready(GameState s) =>
            s.Phase == RunPhase.Wave && !s.LinkActive && s.Time >= s.LinkReadyAt && s.RiftEnergy >= s.Config.riftCost;

        public static void Activate(GameState s, int entry, int exit)
        {
            if (!s.IsLinkAllowed(entry, exit)) return;   // the wave's chart (the Fixed table of GDD §03 in that mode)
            if (Strategies.Send(s, CommandType.SelectRiftEntry, entry) && Strategies.Send(s, CommandType.SelectRiftExit, exit))
                Strategies.Send(s, CommandType.ActivateRift);
        }
    }

    sealed class RandomRift : IRift
    {
        public void Act(GameState s, Random rng)
        {
            if (!RiftRules.Ready(s)) return;
            int start = rng.Next(s.LinkCount);
            for (int i = 0; i < s.LinkCount; i++)
            {
                s.GetLink((start + i) % s.LinkCount, out int a, out int b);
                if (s.LinkCost(a) > s.RiftEnergy) continue;
                RiftRules.Activate(s, a, b);
                return;
            }
        }
    }

    sealed class NoRift : IRift
    {
        public void Act(GameState s, Random rng) { }
    }

    /// <summary>The same link as the Player's scripted player: the first link the wave allows (L1 > M2 while the
    /// mode is Fixed), whenever allowed.</summary>
    sealed class GreedyRift : IRift
    {
        public void Act(GameState s, Random rng)
        {
            if (!RiftRules.Ready(s)) return;
            s.GetLink(0, out int a, out int b);
            RiftRules.Activate(s, a, b);
        }
    }

    /// <summary>Opens the allowed link whose entry has the most enemies walking up to it.</summary>
    sealed class BestPairRift : IRift
    {
        const float Lookback = 6f;        // logic units before the entry that still count as "approaching"
        const int MinApproaching = 2;

        public void Act(GameState s, Random rng)
        {
            if (!RiftRules.Ready(s)) return;
            int bestA = -1, bestB = -1, bestCount = 0;
            for (int i = 0; i < s.LinkCount; i++)
            {
                s.GetLink(i, out int a, out int b);
                var entry = Battlefield.Nodes[a];
                int c = 0;
                foreach (var e in s.Enemies)
                    if (e.alive && e.lane == entry.lane && e.traveled < entry.s && e.traveled >= entry.s - Lookback) c++;
                if (c < MinApproaching) continue;
                if (c > bestCount) { bestCount = c; bestA = a; bestB = b; }
            }
            if (bestA >= 0) RiftRules.Activate(s, bestA, bestB);
        }
    }

    /// <summary>
    /// The fire waiting along the rest of a lane, for the guards on the field at this moment. For each guard it
    /// takes the length of the path ahead that lies inside the guard's range and weights it by the guard's
    /// damage per second against that enemy type. A heuristic for the rift policies and for the pair-gain table
    /// only: it ignores slowing, splash, focus fire and the guided shots an open link carries from the entry side.
    /// </summary>
    public sealed class Coverage
    {
        public const float Step = 0.05f;
        string signature = "";
        float[][][] rest;                        // [enemyType][lane][sample k]: fire met from s = k * Step to the core
        int[] samples;

        // One instance per strategy: the simulator plays many runs in parallel, so this state must never be static.

        /// <summary>Rebuilds the table when the guards on the field changed. Returns true when it rebuilt.</summary>
        public bool Refresh(GameState s)
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < s.Guards.Length; i++)
                sb.Append(s.Guards[i] != null && s.Guards[i].alive ? (char)('A' + s.Guards[i].type) : '-');
            string sig = sb.ToString();
            if (sig == signature && rest != null) return false;
            signature = sig;
            int lanes = Battlefield.Lanes.Length;
            samples = new int[lanes];
            for (int l = 0; l < lanes; l++) samples[l] = (int)Math.Ceiling(Battlefield.Lanes[l].totalLength / Step) + 1;
            rest = new float[s.Config.enemies.Length][][];
            for (int t = 0; t < rest.Length; t++)
            {
                var def = s.Config.enemies[t];
                rest[t] = new float[lanes][];
                for (int l = 0; l < lanes; l++)
                {
                    var lane = Battlefield.Lanes[l];
                    int n = samples[l];
                    var cum = new float[n + 1];
                    for (int k = n - 1; k >= 0; k--)
                    {
                        Vec2 p = lane.PointAt(k * Step);
                        float fire = 0f;
                        for (int g = 0; g < s.Guards.Length; g++)
                        {
                            var gs = s.Guards[g];
                            if (gs == null || !gs.alive) continue;
                            var gd = s.Config.guards[gs.type];
                            if (Vec2.Distance(p, Battlefield.Slots[g].pos) > gd.range) continue;
                            float kept = Math.Max(1f / gd.damage, 1f - def.armor * (1f - gd.armorIgnoredFraction));   // as DamageEnemy resolves it
                            fire += gd.damage * kept / gd.attackIntervalS;
                        }
                        cum[k] = cum[k + 1] + fire * Step;
                    }
                    rest[t][l] = cum;
                }
            }
            return true;
        }

        /// <summary>Fire met by an enemy of this type walking from s on this lane to the core (damage per second x units of path).</summary>
        public float Rest(GameState s, int enemyType, int lane, float fromS)
        {
            Refresh(s);
            var table = rest[enemyType][lane];
            float k = Math.Max(0f, fromS) / Step;
            int i = (int)Math.Floor(k);
            if (i >= table.Length - 1) return 0f;
            return table[i] + (table[i + 1] - table[i]) * (k - i);
        }

        /// <summary>Rest() turned into the damage the enemy would take: divided by its walking speed.</summary>
        public float Damage(GameState s, int enemyType, int lane, float fromS) =>
            Rest(s, enemyType, lane, fromS) / Math.Max(0.01f, s.Config.enemies[enemyType].speed);

        /// <summary>The guards on the field as "slot:type", for a table row.</summary>
        public string Describe(GameState s)
        {
            var parts = new List<string>();
            for (int g = 0; g < s.Guards.Length; g++)
                parts.Add(g + ":" + (s.Guards[g] == null ? "-" : s.Config.guards[s.Guards[g].type].id + (s.Guards[g].alive ? "" : "(dead)")));
            return string.Join(" ", parts);
        }
    }

    /// <summary>
    /// Looks only at the enemies about to cross an entry: close enough to reach it within the channel's lifetime
    /// at their own speed. sensible: the permitted pair with the largest fire gain for those enemies, opened only
    /// when the gain is positive. wrong: the pair with the most negative gain, opened only when one is harmful.
    /// </summary>
    sealed class FireGainRift : IRift
    {
        readonly bool wantGain;
        readonly int minApproaching;
        readonly bool knowsEscorts;                       // opens the link at the Boss's gate for its escorts
        readonly Coverage coverage = new Coverage();
        public FireGainRift(bool wantGain, int minApproaching, bool knowsEscorts = true)
        {
            this.wantGain = wantGain; this.minApproaching = minApproaching; this.knowsEscorts = knowsEscorts;
        }

        public void Act(GameState s, Random rng)
        {
            if (!RiftRules.Ready(s)) return;
            // The Boss's escorts (2026-11-27): while they walk up to the Boss's gate they are its shield, and a link
            // opened there carries them off. A player who knows that opens it whatever the fire gain says.
            if (knowsEscorts && EscortsAtTheGate(s, out int ea, out int eb)) { RiftRules.Activate(s, ea, eb); return; }
            coverage.Refresh(s);
            int bestA = -1, bestB = -1;
            float bestGain = wantGain ? 0.0001f : -0.0001f;
            for (int i = 0; i < s.LinkCount; i++)
            {
                s.GetLink(i, out int a, out int b);
                if (a < 0 || s.LinkCost(a) > s.RiftEnergy) continue;
                var entry = Battlefield.Nodes[a];
                var exit = Battlefield.Nodes[b];
                int count = 0;
                float gain = 0f;
                for (int e = 0; e < s.Enemies.Count; e++)
                {
                    var en = s.Enemies[e];
                    if (!s.CanTravel(en, a) || en.lane != entry.lane || en.traveled >= entry.s) continue;
                    if (en.traveled < entry.s - s.Config.enemies[en.type].speed * s.Config.riftDurationS) continue;
                    count++;
                    float after = coverage.Rest(s, en.type, exit.lane, exit.s);
                    if (Battlefield.IsExit(b) && (s.Config.riftChartMode == RiftChartMode.Tactical || s.Config.riftChartMode == RiftChartMode.Gather))
                        after += s.Config.ambushHoldS * (after - coverage.Rest(s, en.type, exit.lane, exit.s + 1f)) * s.Config.enemies[en.type].speed;
                    gain += after - coverage.Rest(s, en.type, entry.lane, entry.s);
                }
                if (count < minApproaching) continue;
                if (wantGain && Battlefield.IsExit(a) && count < 2) continue;
                if (wantGain && Battlefield.IsEntry(b) && Battlefield.IsEntry(a)) gain *= .55f; // clustered targets share fire
                if (wantGain ? gain > bestGain : gain < bestGain) { bestGain = gain; bestA = a; bestB = b; }
            }
            if (bestA >= 0) RiftRules.Activate(s, bestA, bestB);
        }

        /// <summary>
        /// Two or more escorts of the Boss are between the outer gate of its lane and the Boss, and the wave's chart
        /// allows a link from that gate: it gives the entry and the exit with the most fire along the rest of its lane.
        /// </summary>
        static bool EscortsAtTheGate(GameState s, out int entry, out int exit)
        {
            entry = exit = -1;
            var boss = s.BossUnit;
            if (boss == null) return false;
            int approaching = 0;
            foreach (var e in s.Enemies)
                if (e.alive && e.escort && e.lane == boss.lane && e.traveled < boss.traveled) approaching++;
            if (approaching < 2) return false;
            for (int i = 0; i < s.LinkCount; i++)
            {
                s.GetLink(i, out int a, out int b);
                if (!Battlefield.IsEntry(a) || Battlefield.Nodes[a].lane != boss.lane) continue;
                entry = a; exit = b;
                if (Battlefield.IsExit(b)) break; // forward pins the escorts away from the Boss
            }
            return entry >= 0;
        }
    }
}
