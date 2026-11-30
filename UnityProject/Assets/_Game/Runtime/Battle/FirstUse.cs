// Logs the first time each visual system is used in a battle (2026-11-26).
//
// Why: three frames of every battle took 33-37 ms at the same game times (Perf17_Q66dev: 52.6 s, 102.1 s, 108.9 s)
// while the rest stayed under 4 ms, and nothing in the battle log falls at those times. A thing used for the first
// time (a model instantiated, a shader variant compiled, a mesh uploaded) is the usual cause of such a frame. Each
// "[FIRST] ..." line names what was used for the first time and when, so that a slow frame can be read against it.
// Presentation only: one hash lookup per call, nothing after the first time.
using System;
using System.Collections.Generic;
using UnityEngine;

namespace BeyondSight.Battle
{
    public static class FirstUse
    {
        static readonly HashSet<string> Seen = new HashSet<string>();
        public static Func<float> Clock { private get; set; }
        public static void Reset() => Seen.Clear();

        // Off unless the launch has -bsTrace: a Debug.Log costs 1-10 ms in a Player on this machine (the trace of
        // build Q74 caught one at 9.9 ms), and these lines fall on exactly the frames that are being studied.
        public static bool On;

        public static void Mark(string what)
        {
            if (!On || !Seen.Add(what)) return;
            Debug.Log("[FIRST] " + what + " battleTime=" + (Clock != null ? Clock().ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) : "-") +
                      " time=" + Time.time.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture));
        }
    }
}
