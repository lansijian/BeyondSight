// World contract: how rules-space (Battlefield, logic units) maps to world metres.
// Art, props, camera and gameplay views all go through here so geometry and rules agree.
// The road in the world IS the rules lane: Battlefield.Lane* has dense vertices (see Tools/py/layout.py)
// and WorldLayoutData carries a walk height for each of them.
using BeyondSight.Core.Rules;
using UnityEngine;

namespace BeyondSight.Boot
{
    public static class WorldMap
    {
        /// <summary>Metres per logic unit. Runner ~1.44 u/s = 2.3 m/s, armored ~0.77 u/s = 1.2 m/s.</summary>
        public const float S = 1.6f;

        public static float CoreTopY => WorldLayoutData.LaneHeights[1][WorldLayoutData.LaneHeights[1].Length - 1];

        public static Vector3 ToWorld(Vec2 p, float y = 0f) => new Vector3(p.x * S, y, p.y * S);

        /// <summary>Walk-surface height (m) along a lane at rules arc length s (linear between vertices).</summary>
        public static float LaneHeightAt(int lane, float s)
        {
            var path = Battlefield.Lanes[lane];
            var hs = WorldLayoutData.LaneHeights[lane];
            if (s <= 0f) return hs[0];
            for (int i = 1; i < path.points.Length; i++)
            {
                if (s <= path.cumulative[i])
                {
                    float seg = path.cumulative[i] - path.cumulative[i - 1];
                    float t = seg <= 0f ? 0f : (s - path.cumulative[i - 1]) / seg;
                    return Mathf.Lerp(hs[i - 1], hs[i], t);
                }
            }
            return hs[hs.Length - 1];
        }

        public static Vector3 LaneWorld(int lane, float s)
        {
            var p = Battlefield.Lanes[lane].PointAt(s);
            return ToWorld(p, LaneHeightAt(lane, s));
        }

        /// <summary>Pad height (m) of a guard slot. Designed in Tools/py/layout.py; slots beside stairs sit on terraces.</summary>
        public static float SlotHeight(int slot) => WorldLayoutData.SlotHeights[slot];

        /// <summary>Surface height at an arbitrary rules-space point = height of the nearest lane vertex.</summary>
        public static float NearestLaneHeight(Vec2 p)
        {
            float best = float.MaxValue, h = 0f;
            for (int l = 0; l < 3; l++)
            {
                var pts = Battlefield.Lanes[l].points;
                for (int i = 0; i < pts.Length; i++)
                {
                    float d = Vec2.Distance(p, pts[i]);
                    if (d < best) { best = d; h = WorldLayoutData.LaneHeights[l][i]; }
                }
            }
            return h;
        }

        /// <summary>
        /// The height of the surface a foot stands on under a world point (2026-11-28). Off a stair it is the lane's
        /// height there; on a stair, the top of the step the point is over. Until then a foot was put on the height of
        /// the nearest lane vertex (NearestLaneHeight): on a stair that is the pitch line sampled every 0.8 m, so a
        /// foot came down up to 0.3 m above a step or through it.
        /// </summary>
        public static float SurfaceHeight(Vector3 world)
        {
            Vec2 p = new Vec2(world.x / S, world.z / S);
            int lane = 0;
            float s = 0f, best = float.MaxValue;
            for (int l = 0; l < Battlefield.Lanes.Length; l++)
            {
                var pts = Battlefield.Lanes[l].points;
                var cum = Battlefield.Lanes[l].cumulative;
                for (int i = 0; i < pts.Length - 1; i++)
                {
                    var a = pts[i];
                    float dx = pts[i + 1].x - a.x, dy = pts[i + 1].y - a.y, l2 = dx * dx + dy * dy;
                    float t = l2 <= 0f ? 0f : Mathf.Clamp01(((p.x - a.x) * dx + (p.y - a.y) * dy) / l2);
                    float d = Vec2.Distance(p, new Vec2(a.x + dx * t, a.y + dy * t));
                    if (d < best) { best = d; lane = l; s = cum[i] + t * Mathf.Sqrt(l2); }
                }
            }
            return SurfaceHeight(lane, s);
        }

        /// <summary>The surface at arc length s (rules units) along a lane: the top of a step on a stair, else the lane's height.</summary>
        public static float SurfaceHeight(int lane, float s)
        {
            var stairs = WorldLayoutData.Stairs[lane];
            for (int k = 0; k < stairs.Length; k++)
            {
                var st = stairs[k];                       // s0, s1, h0, h1, steps
                if (s < st[0] || s >= st[1]) continue;
                int steps = (int)st[4];
                float tread = (st[1] - st[0]) / steps;
                int step = Mathf.Clamp((int)((s - st[0]) / tread), 0, steps - 1);
                // The pitch line at the middle of the step, which is where the step's top was built.
                return st[2] + (st[3] - st[2]) * ((step + 0.5f) * tread / (st[1] - st[0]));
            }
            return LaneHeightAt(lane, s);
        }

        /// <summary>True while arc length s (rules units) on a lane lies on one of its stairs.</summary>
        public static bool OnStair(int lane, float s)
        {
            var stairs = WorldLayoutData.Stairs[lane];
            for (int k = 0; k < stairs.Length; k++)
                if (s >= stairs[k][0] && s < stairs[k][1]) return true;
            return false;
        }
    }
}
