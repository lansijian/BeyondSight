// Pure logic geometry: 2D vector + lane polylines + rift node definitions.
// NO UnityEngine dependency. Logic coordinates: normalized GDD coords * 10.
using System.Collections.Generic;

namespace BeyondSight.Core.Rules
{
    public struct Vec2
    {
        public float x, y;
        public Vec2(float x, float y) { this.x = x; this.y = y; }
        public static Vec2 operator +(Vec2 a, Vec2 b) => new Vec2(a.x + b.x, a.y + b.y);
        public static Vec2 operator -(Vec2 a, Vec2 b) => new Vec2(a.x - b.x, a.y - b.y);
        public static Vec2 operator *(Vec2 a, float f) => new Vec2(a.x * f, a.y * f);
        public static float Distance(Vec2 a, Vec2 b)
        {
            float dx = a.x - b.x, dy = a.y - b.y;
            return (float)System.Math.Sqrt(dx * dx + dy * dy);
        }
        public override string ToString() => "(" + x.ToString("0.##") + "," + y.ToString("0.##") + ")";
    }

    /// <summary>One lane polyline (entry at north, converging to core K).</summary>
    public sealed class LanePath
    {
        public readonly Vec2[] points;
        public readonly float[] cumulative; // cumulative[i] = arc length at points[i]
        public readonly float totalLength;

        public LanePath(Vec2[] pts)
        {
            points = pts;
            cumulative = new float[pts.Length];
            cumulative[0] = 0f;
            for (int i = 1; i < pts.Length; i++)
                cumulative[i] = cumulative[i - 1] + Vec2.Distance(pts[i - 1], pts[i]);
            totalLength = cumulative[pts.Length - 1];
        }

        /// <summary>Position at arc length s along the path.</summary>
        public Vec2 PointAt(float s)
        {
            if (s <= 0f) return points[0];
            for (int i = 1; i < points.Length; i++)
            {
                if (s <= cumulative[i])
                {
                    float segLen = cumulative[i] - cumulative[i - 1];
                    float t = segLen <= 0f ? 0f : (s - cumulative[i - 1]) / segLen;
                    return points[i - 1] + (points[i] - points[i - 1]) * t;
                }
            }
            return points[points.Length - 1];
        }
    }

    public sealed class RiftNodeDef
    {
        public int index;      // 0..5
        public string name;    // L1 L2 M1 M2 R1 R2
        public int lane;       // 0=L 1=M 2=R
        public float s;        // arc length along lane path
        public Vec2 pos;       // computed position (on the road)

        public RiftNodeDef(int index, string name, int lane, float s, LanePath lanePath)
        {
            this.index = index; this.name = name; this.lane = lane; this.s = s;
            this.pos = lanePath.PointAt(s);
        }
    }

    public sealed class GuardSlotDef
    {
        public int index;
        public Vec2 pos;
        public GuardSlotDef(int index, Vec2 pos) { this.index = index; this.pos = pos; }
    }

    /// <summary>Authoritative battlefield geometry. GDD §03: K=(0,-1)*10, entries L/M/R=(±0.8,1)*10.</summary>
    public static class Battlefield
    {
        public static readonly LanePath LaneL = new LanePath(new Vec2[] {
            new Vec2(-8f, 10f), new Vec2(-8.363f, 9.653f), new Vec2(-8.717f, 9.296f), new Vec2(-9.063f, 8.932f),
            new Vec2(-9.4f, 8.559f), new Vec2(-9.726f, 8.177f), new Vec2(-10.039f, 7.784f), new Vec2(-10.334f, 7.377f),
            new Vec2(-10.603f, 6.953f), new Vec2(-10.834f, 6.507f), new Vec2(-10.993f, 6.031f), new Vec2(-11.057f, 5.534f),
            new Vec2(-11.06f, 5.031f), new Vec2(-11.016f, 4.531f), new Vec2(-10.933f, 4.036f), new Vec2(-10.82f, 3.546f),
            new Vec2(-10.68f, 3.064f), new Vec2(-10.516f, 2.589f), new Vec2(-10.332f, 2.121f), new Vec2(-10.128f, 1.662f),
            new Vec2(-9.905f, 1.212f), new Vec2(-9.663f, 0.772f), new Vec2(-9.398f, 0.345f), new Vec2(-9.093f, -0.054f),
            new Vec2(-8.751f, -0.422f), new Vec2(-8.381f, -0.762f), new Vec2(-7.994f, -1.082f), new Vec2(-7.595f, -1.388f),
            new Vec2(-7.191f, -1.686f), new Vec2(-6.785f, -1.982f), new Vec2(-6.382f, -2.283f), new Vec2(-5.987f, -2.592f),
            new Vec2(-5.603f, -2.916f), new Vec2(-5.235f, -3.259f), new Vec2(-4.888f, -3.622f), new Vec2(-4.555f, -3.999f),
            new Vec2(-4.231f, -4.382f), new Vec2(-3.912f, -4.771f), new Vec2(-3.598f, -5.163f), new Vec2(-3.287f, -5.558f),
            new Vec2(-2.979f, -5.955f), new Vec2(-2.674f, -6.354f), new Vec2(-2.371f, -6.754f), new Vec2(-2.069f, -7.156f),
            new Vec2(-1.769f, -7.559f), new Vec2(-1.471f, -7.963f), new Vec2(-1.174f, -8.369f), new Vec2(-0.878f, -8.775f),
            new Vec2(-0.584f, -9.182f), new Vec2(-0.291f, -9.591f), new Vec2(0f, -10f) });
        public static readonly LanePath LaneM = new LanePath(new Vec2[] {
            new Vec2(0f, 10f), new Vec2(0.064f, 9.509f), new Vec2(0.126f, 9.017f), new Vec2(0.188f, 8.526f),
            new Vec2(0.248f, 8.034f), new Vec2(0.308f, 7.542f), new Vec2(0.367f, 7.05f), new Vec2(0.425f, 6.558f),
            new Vec2(0.482f, 6.066f), new Vec2(0.537f, 5.574f), new Vec2(0.591f, 5.082f), new Vec2(0.643f, 4.589f),
            new Vec2(0.694f, 4.096f), new Vec2(0.742f, 3.603f), new Vec2(0.787f, 3.11f), new Vec2(0.829f, 2.616f),
            new Vec2(0.866f, 2.122f), new Vec2(0.894f, 1.628f), new Vec2(0.906f, 1.132f), new Vec2(0.891f, 0.637f),
            new Vec2(0.855f, 0.143f), new Vec2(0.805f, -0.35f), new Vec2(0.75f, -0.842f), new Vec2(0.702f, -1.335f),
            new Vec2(0.673f, -1.83f), new Vec2(0.679f, -2.325f), new Vec2(0.739f, -2.816f), new Vec2(0.881f, -3.29f),
            new Vec2(1.123f, -3.721f), new Vec2(1.421f, -4.116f), new Vec2(1.74f, -4.495f), new Vec2(2.049f, -4.883f),
            new Vec2(2.307f, -5.304f), new Vec2(2.444f, -5.778f), new Vec2(2.393f, -6.268f), new Vec2(2.224f, -6.733f),
            new Vec2(2.005f, -7.177f), new Vec2(1.758f, -7.606f), new Vec2(1.491f, -8.024f), new Vec2(1.212f, -8.433f),
            new Vec2(0.921f, -8.834f), new Vec2(0.622f, -9.229f), new Vec2(0.315f, -9.618f), new Vec2(0f, -10f) });
        public static readonly LanePath LaneR = new LanePath(new Vec2[] {
            new Vec2(8f, 10f), new Vec2(8.363f, 9.653f), new Vec2(8.717f, 9.296f), new Vec2(9.063f, 8.932f),
            new Vec2(9.4f, 8.559f), new Vec2(9.726f, 8.177f), new Vec2(10.039f, 7.784f), new Vec2(10.334f, 7.377f),
            new Vec2(10.603f, 6.953f), new Vec2(10.834f, 6.507f), new Vec2(10.993f, 6.031f), new Vec2(11.057f, 5.534f),
            new Vec2(11.06f, 5.031f), new Vec2(11.016f, 4.531f), new Vec2(10.933f, 4.036f), new Vec2(10.82f, 3.546f),
            new Vec2(10.68f, 3.064f), new Vec2(10.516f, 2.589f), new Vec2(10.332f, 2.121f), new Vec2(10.128f, 1.662f),
            new Vec2(9.905f, 1.212f), new Vec2(9.663f, 0.772f), new Vec2(9.398f, 0.345f), new Vec2(9.093f, -0.054f),
            new Vec2(8.751f, -0.422f), new Vec2(8.381f, -0.762f), new Vec2(7.994f, -1.082f), new Vec2(7.595f, -1.388f),
            new Vec2(7.191f, -1.686f), new Vec2(6.785f, -1.982f), new Vec2(6.382f, -2.283f), new Vec2(5.987f, -2.592f),
            new Vec2(5.603f, -2.916f), new Vec2(5.235f, -3.259f), new Vec2(4.888f, -3.622f), new Vec2(4.555f, -3.999f),
            new Vec2(4.231f, -4.382f), new Vec2(3.912f, -4.771f), new Vec2(3.598f, -5.163f), new Vec2(3.287f, -5.558f),
            new Vec2(2.979f, -5.955f), new Vec2(2.674f, -6.354f), new Vec2(2.371f, -6.754f), new Vec2(2.069f, -7.156f),
            new Vec2(1.769f, -7.559f), new Vec2(1.471f, -7.963f), new Vec2(1.174f, -8.369f), new Vec2(0.878f, -8.775f),
            new Vec2(0.584f, -9.182f), new Vec2(0.291f, -9.591f), new Vec2(0f, -10f) });

        public static readonly LanePath[] Lanes = { LaneL, LaneM, LaneR };
        public static readonly Vec2 CorePos = new Vec2(0f, -10f);

        // Rift nodes ON the roads (GDD §03). PRODUCTION PATCH P2: positions come from Tools/py/layout.py.
        public static readonly RiftNodeDef[] Nodes =
        {
            new RiftNodeDef(0, "L1", 0, 3f, LaneL),
            new RiftNodeDef(1, "L2", 0, 12.8f, LaneL),
            new RiftNodeDef(2, "M1", 1, 2.6f, LaneM),
            new RiftNodeDef(3, "M2", 1, 8.8f, LaneM),
            new RiftNodeDef(4, "R1", 2, 3f, LaneR),
            new RiftNodeDef(5, "R2", 2, 12.8f, LaneR),
        };

        // Guard slots OUTSIDE the lanes, never overlapping nodes (GDD §03).
        public static readonly GuardSlotDef[] Slots =
        {
            new GuardSlotDef(0, new Vec2(-7.5f, 3.5f)),
            new GuardSlotDef(1, new Vec2(-7f, -6f)),
            new GuardSlotDef(2, new Vec2(-3f, 3.2f)),
            new GuardSlotDef(3, new Vec2(4.6f, 3.2f)),
            new GuardSlotDef(4, new Vec2(7.5f, 3.5f)),
            new GuardSlotDef(5, new Vec2(7f, -6f)),
            new GuardSlotDef(6, new Vec2(0f, -5.9f)),
        };

        // The two rings. The outer gates stand near the far end of each lane and are the ENTRIES of a link; the
        // inner gates stand near the core and are its EXITS. Entry k and exit k are on lane k (L, M, R).
        public static readonly int[] Entries = { 0, 2, 4 };   // L1 M1 R1
        public static readonly int[] Exits = { 1, 3, 5 };     // L2 M2 R2

        /// <summary>
        /// GDD §03 directed pairs: L1>M2, M1>L2, R1>M2, M1>R2. The same in every wave.
        /// Until 2026-11-27 these were the only links the rules allowed; they are what RiftChartMode.Fixed plays.
        /// Which links a wave allows is GameState.IsLinkAllowed (one chart per wave since 2026-11-27).
        /// </summary>
        public static readonly int[,] PermittedPairs =
        {
            { 0, 3 }, // L1 -> M2
            { 2, 1 }, // M1 -> L2
            { 4, 3 }, // R1 -> M2
            { 2, 5 }, // M1 -> R2
        };

        public static bool IsPermittedPair(int entryIdx, int exitIdx)
        {
            for (int i = 0; i < PermittedPairs.GetLength(0); i++)
                if (PermittedPairs[i, 0] == entryIdx && PermittedPairs[i, 1] == exitIdx) return true;
            return false;
        }

        /// <summary>True for a link that leads from an outer gate to an inner gate on another lane.</summary>
        public static bool IsCrossLane(int entryIdx, int exitIdx)
        {
            return IsEntry(entryIdx) && IsExit(exitIdx) && Nodes[entryIdx].lane != Nodes[exitIdx].lane;
        }

        public static bool IsEntry(int node) => node == 0 || node == 2 || node == 4;
        public static bool IsExit(int node) => node == 1 || node == 3 || node == 5;

        /// <summary>Sanity check: from each node's exit the successor path must reach K without loops/out-of-range.</summary>
        public static string ValidateExits()
        {
            var problems = new List<string>();
            for (int i = 0; i < Nodes.Length; i++)
            {
                var n = Nodes[i];
                if (n.s <= 0f || n.s >= Lanes[n.lane].totalLength)
                    problems.Add(n.name + ": node arc position out of lane range");
            }
            // Directed pairs must lead toward the core: exit node must exist and be on a valid lane.
            for (int i = 0; i < PermittedPairs.GetLength(0); i++)
            {
                var exit = Nodes[PermittedPairs[i, 1]];
                if (exit.s >= Lanes[exit.lane].totalLength)
                    problems.Add(exit.name + ": exit cannot reach K");
            }
            return problems.Count == 0 ? null : string.Join("; ", problems);
        }
    }
}
