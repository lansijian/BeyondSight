"""World layout generator v3. Rules geometry is the single source of truth.

Outputs
  1. patches Battlefield.cs      lane vertices (0.5 u spacing), node arc positions, slot positions
  2. WorldLayoutData.cs          per-vertex walk heights, node heights, slot pad heights, segment table
  3. AssetManifest/world_layout.json   everything the environment artists need, in UNITY world metres
  4. Docs/img/layout_topdown.png + layout_profile.png   visual check

Design input is rules units (x,y) + a HEIGHT PROFILE per lane made of explicit segments:
   flat   constant height (plateau, landing, bridge deck)
   stair  linear pitch line (stepped geometry sits on this line; the character ROOT follows the line, feet IK to treads)
Heights are in metres, x/z in rules units * S (S = 1.6 m/unit).

Unity world: x = ux*S, z = uy*S, y = height.  Blender world (for env modelling): (bx,by,bz) = (-X, -Z, Y).
"""
import json, math, os, re
from PIL import Image, ImageDraw

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
BF = os.path.join(ROOT, "UnityProject", "Assets", "_Game", "Runtime", "Core", "Rules", "Battlefield.cs")
WLD = os.path.join(ROOT, "UnityProject", "Assets", "_Game", "Runtime", "Boot", "WorldLayoutData.cs")
S = 1.6
STEP_U = 0.5

LANES = {
    "L": [(-8.0, 10.0), (-11.0, 6.0), (-9.5, 0.5), (-5.0, -3.5), (0.0, -10.0)],
    # 2026-11-27: the lower course of the middle lane bends a little to the right, round the guard pad that stands
    # on the axis before the core (slot 6). Until then the lane ran straight into the core and the pad would have
    # stood in the middle of the road. The bend begins below the stair foot and is walked on the forecourt paving.
    "M": [(0.0, 10.0), (0.9, 1.5), (0.78, -3.0), (2.45, -5.9), (0.0, -10.0)],
    "R": [(8.0, 10.0), (11.0, 6.0), (9.5, 0.5), (5.0, -3.5), (0.0, -10.0)],
}
# (kind, s_start_u, s_end_u, h_start, h_end)   s measured along the lane from the spawn
#   flat   road of full width on level ground
#   stair  linear pitch line (stepped geometry sits on this line; the character ROOT follows the line, feet IK to treads)
#   court  level ground inside the forecourt round the core: no road of full width, only a footpath (2026-11-27)
# 2026-11-26: each long stair is two flights with a landing between them (1 unit = 1.6 m). The ends of every lane
# are where they were and no rift node or guard slot sits on a stair, so the rules, the nodes and the slots do
# not move; only the walk height between the ends changes. Every stair is a little steeper than before, because the
# landing takes 1 unit out of the horizontal run: L and R go from one 29.8 degree ramp over 6 units to two 2.5-unit
# flights at 34.5 degrees; M from 26.3 degrees over 9.5 units to two flights (4.5 and 4 units) at 28.9 degrees.
# 2026-11-27, the defence in depth of the rift exits: the inner gates (L2, M2, R2) moved from the plaza, 8.9-12.0 m
# from the core, onto the landings between the two flights, 18.5-20 m from the core (Tools/py/layout.py is the one
# place; Docs/VERIFICATION_LOG.md 9.38). The landings were made long enough to stand a gate on: L and R 2.5 units
# (4.0 m; both flights stay 2.5 units at 34.5 degrees, so the stair block starts 1.5 units nearer the spawn); M 3
# units (4.8 m; two flights of 3.75 units at 33.5 and 30.5 degrees, the stair ends 1 unit nearer the core). The outer
# gates L1, R1 moved 2.1 units toward the spawn so that units walk through them before they come within melee range
# of a guard. The last stretch of every lane is the forecourt ("court"): the road of full width stops at the gold
# ring 8.75 m round the core and a footpath of COURT_PATH_M follows the lane from there to the core.
PROFILE = {
    "L": [("flat", 0.0, 9.0, 6.0, 6.0), ("stair", 9.0, 11.5, 6.0, 3.25), ("flat", 11.5, 14.0, 3.25, 3.25),
          ("stair", 14.0, 16.5, 3.25, 0.5), ("flat", 16.5, "court", 0.5, 0.5), ("court", "court", None, 0.5, 0.5)],
    "R": [("flat", 0.0, 9.0, 6.0, 6.0), ("stair", 9.0, 11.5, 6.0, 3.25), ("flat", 11.5, 14.0, 3.25, 3.25),
          ("stair", 14.0, 16.5, 3.25, 0.5), ("flat", 16.5, "court", 0.5, 0.5), ("court", "court", None, 0.5, 0.5)],
    "M": [("flat", 0.0, 3.5, 8.0, 8.0), ("stair", 3.5, 7.25, 8.0, 4.03), ("flat", 7.25, 10.25, 4.03, 4.03),
          ("stair", 10.25, 14.0, 4.03, 0.5), ("court", 14.0, None, 0.5, 0.5)],
}
# The radius of the forecourt round the core, in metres (the gold ring of the plaza inlay, env_islands.py). A lane's
# last "court" segment starts where the lane is this far from the core; on M it starts at the stair foot, because
# the road of full width there would have run into the pad before the core.
COURT_R_M = 8.75
# (index, name, lane, arc position in units from the spawn). Round numbers on purpose: every gate stands on level
# ground, never on a stair (the test Battlefield_GuardSlotsDoNotOverlapRiftNodes and layout's report check the rest).
# 2026-11-27: L1/R1 5.1 -> 3.0 (see PROFILE), L2/R2 17.6 -> 12.8 (the L/R landings), M2 14.5 -> 8.8 (the M landing).
NODES = [(0, "L1", "L", 3.0), (1, "L2", "L", 12.8),
         (2, "M1", "M", 2.6), (3, "M2", "M", 8.8),
         (4, "R1", "R", 3.0), (5, "R2", "R", 12.8)]
# 2026-11-27: slot 6 on the axis in front of the core, 6.6 m from its centre (the core machine is 3.6 m round, the
# pad 1.9 m): the last line. The L and R lanes pass 4.6 m either side of it, the M lane bends round it (LANES).
SLOTS = [(-7.5, 3.5), (-7.0, -6.0), (-3.0, 3.2), (4.6, 3.2), (7.5, 3.5), (7.0, -6.0), (0.0, -5.9)]
# Designed terrace height for slots that sit beside a stair (a terrace platform is modelled there)
SLOT_H_OVERRIDE = {2: 5.3, 3: 5.3}
CORE = (0.0, -10.0)
ROAD_WIDTH_M = 5.0
STAIR_RISER_M = 0.17
COURT_PATH_M = 2.4      # width of the footpath every lane leaves inside the forecourt


def catmull(ctrl, per=40):
    p = [ctrl[0]] + list(ctrl) + [ctrl[-1]]
    out = []
    for i in range(1, len(p) - 2):
        p0, p1, p2, p3 = p[i - 1], p[i], p[i + 1], p[i + 2]
        def tj(t, a, b): return t + max(math.dist(a, b) ** 0.5, 1e-4)
        t0 = 0.0; t1 = tj(t0, p0, p1); t2 = tj(t1, p1, p2); t3 = tj(t2, p2, p3)
        for k in range(per):
            t = t1 + (t2 - t1) * k / per
            L = lambda a, b, ta, tb: tuple((tb - t) / (tb - ta) * a[j] + (t - ta) / (tb - ta) * b[j] for j in range(2))
            a1 = L(p0, p1, t0, t1); a2 = L(p1, p2, t1, t2); a3 = L(p2, p3, t2, t3)
            b1 = L(a1, a2, t0, t2); b2 = L(a2, a3, t1, t3)
            out.append(L(b1, b2, t1, t2))
    out.append(ctrl[-1])
    return out


def arclen(pts):
    c = [0.0]
    for a, b in zip(pts, pts[1:]): c.append(c[-1] + math.dist(a, b))
    return c


def resample(poly, step):
    cum = arclen(poly); total = cum[-1]
    n = max(2, round(total / step)); out = []; j = 0
    for i in range(n + 1):
        d = total * i / n
        while j < len(cum) - 2 and cum[j + 1] < d: j += 1
        seg = cum[j + 1] - cum[j]; t = 0 if seg <= 0 else (d - cum[j]) / seg
        out.append(tuple(poly[j][k] + (poly[j + 1][k] - poly[j][k]) * t for k in range(2)))
    out[0] = poly[0]; out[-1] = poly[-1]
    return out


def project(pts, cum, target):
    best = (1e9, 0.0)
    for i in range(len(pts) - 1):
        a, b = pts[i], pts[i + 1]
        dx, dy = b[0] - a[0], b[1] - a[1]; l2 = dx * dx + dy * dy
        t = 0 if l2 == 0 else max(0, min(1, ((target[0] - a[0]) * dx + (target[1] - a[1]) * dy) / l2))
        px, py = a[0] + dx * t, a[1] + dy * t
        d = math.hypot(target[0] - px, target[1] - py)
        if d < best[0]: best = (d, cum[i] + t * math.sqrt(l2))
    return best[1]


def point_at(pts, cum, s):
    """Point of a lane (as resampled) at arc length s."""
    j = min(max(i for i in range(len(cum)) if cum[i] <= s), len(pts) - 2)
    t = (s - cum[j]) / max(cum[j + 1] - cum[j], 1e-9)
    return (pts[j][0] + (pts[j + 1][0] - pts[j][0]) * t, pts[j][1] + (pts[j + 1][1] - pts[j][1]) * t)


def profile_of(lane, total_u):
    """PROFILE of a lane with "court" replaced by the arc position where the lane is COURT_R_M from the core."""
    c = total_u - COURT_R_M / S
    return [(kind, c if s0 == "court" else s0, c if s1 == "court" else s1, h0, h1) for kind, s0, s1, h0, h1 in PROFILE[lane]]


def height_at(lane, s_u, total_u):
    for kind, s0, s1, h0, h1 in profile_of(lane, total_u):
        e = total_u if s1 is None else s1
        if s_u <= e + 1e-9:
            if e - s0 <= 1e-9: return h1
            t = min(max((s_u - s0) / (e - s0), 0.0), 1.0)
            return h0 + (h1 - h0) * t
    return PROFILE[lane][-1][4]


def f(v):
    t = ("%.3f" % v).rstrip("0").rstrip(".")
    return t if t not in ("", "-0") else "0"


def main():
    lanes = {}
    for n, c in LANES.items():
        pts = resample(catmull(c), STEP_U)
        cum = arclen(pts)
        hs = [height_at(n, s, cum[-1]) for s in cum]
        lanes[n] = (pts, cum, hs)

    nodes = []
    for idx, nm, ln, s in NODES:
        pts, cum, hs = lanes[ln]
        s = round(s, 1)
        kind = next(k for k, s0, s1, h0, h1 in profile_of(ln, cum[-1]) if s <= (cum[-1] if s1 is None else s1) + 1e-9)
        assert kind in ("flat", "court"), "gate %s stands on a %s" % (nm, kind)
        nodes.append((idx, nm, ln, s, height_at(ln, s, cum[-1])))

    # ---------------- patch Battlefield.cs (the whole node and slot tables, so that a slot can be added)
    src = open(BF, encoding="utf-8").read()
    for key, nm in (("LaneL", "L"), ("LaneM", "M"), ("LaneR", "R")):
        pts = lanes[nm][0]
        rows = []
        for i in range(0, len(pts), 4):
            rows.append(", ".join("new Vec2(%sf, %sf)" % (f(p[0]), f(p[1])) for p in pts[i:i + 4]))
        new = "public static readonly LanePath %s = new LanePath(new Vec2[] {\n            %s });" % (key, ",\n            ".join(rows))
        src, k = re.subn(r"public static readonly LanePath %s = new LanePath\(new Vec2\[\] \{.*?\}\);" % key, lambda m: new, src, flags=re.S)
        assert k == 1, key
    lane_i = {"L": 0, "M": 1, "R": 2}
    node_block = ("        public static readonly RiftNodeDef[] Nodes =\n        {\n" +
                  ",\n".join('            new RiftNodeDef(%d, "%s", %d, %sf, Lane%s)' % (idx, nm, lane_i[ln], f(s), ln) for idx, nm, ln, s, h in nodes) +
                  ",\n        };\n")
    src, k = re.subn(r"        public static readonly RiftNodeDef\[\] Nodes =\n        \{.*?\n        \};\n", lambda m: node_block, src, flags=re.S)
    assert k == 1, "Nodes"
    slot_block = ("        public static readonly GuardSlotDef[] Slots =\n        {\n" +
                  ",\n".join("            new GuardSlotDef(%d, new Vec2(%sf, %sf))" % (i, f(x), f(y)) for i, (x, y) in enumerate(SLOTS)) +
                  ",\n        };\n")
    src, k = re.subn(r"        public static readonly GuardSlotDef\[\] Slots =\n        \{.*?\n        \};\n", lambda m: slot_block, src, flags=re.S)
    assert k == 1, "Slots"
    open(BF, "w", encoding="utf-8", newline="\n").write(src)

    # ---------------- slot pad heights: height of the nearest lane point, snapped to flats
    slot_h, slot_info = [], []
    for i, (x, y) in enumerate(SLOTS):
        best = (1e9, 0.0, "")
        for n in "LMR":
            pts, cum, hs = lanes[n]
            for p, h in zip(pts, hs):
                d = math.dist((x, y), p)
                if d < best[0]: best = (d, h, n)
        h = best[1]
        for flat in (0.5, 6.0, 8.0):
            if abs(h - flat) < 0.35: h = flat
        h = SLOT_H_OVERRIDE.get(i, h)
        slot_h.append(round(h, 2)); slot_info.append((best[2], best[0] * S))

    # ---------------- WorldLayoutData.cs
    L = ["// GENERATED by Tools/py/layout.py. Do not edit.",
         "// LaneHeights[l][i] = walk height (m) at Battlefield.Lane*.points[i]. Stairs are a straight pitch line;",
         "// the stepped geometry sits on that line and feet are IK-planted on the treads.",
         "namespace BeyondSight.Boot", "{", "    public static class WorldLayoutData", "    {",
         "        public const float RoadWidth = %sf;" % f(ROAD_WIDTH_M),
         "        public const float StairRiser = %sf;" % f(STAIR_RISER_M),
         # CourtRadius: the forecourt round the core, in metres; inside it a lane is laid as a footpath CourtPath wide
         "        public const float CourtRadius = %sf;" % f(COURT_R_M),
         "        public const float CourtPath = %sf;" % f(COURT_PATH_M),
         "        public static readonly float[][] LaneHeights =", "        {"]
    for n in "LMR":
        hs = lanes[n][2]
        rows = [", ".join(f(h) + "f" for h in hs[i:i + 12]) for i in range(0, len(hs), 12)]
        L.append("            new float[] {\n                " + ",\n                ".join(rows) + " },")
    L += ["        };", "        public static readonly float[] NodeHeights = { " + ", ".join(f(n[4]) + "f" for n in nodes) + " };",
          "        public static readonly float[] SlotHeights = { " + ", ".join(f(h) + "f" for h in slot_h) + " };",
          # where the forecourt begins on each lane (arc position in units): from there the lane is laid as a footpath
          "        public static readonly float[] CourtStart = { " +
          ", ".join(f(next(s0 for k, s0, s1, h0, h1 in profile_of(n, lanes[n][1][-1]) if k == "court")) + "f" for n in "LMR") + " };"]
    # The stairs of each lane (2026-11-28): the same segments, as the game needs them to put a foot on a step.
    # A step's top is the pitch line at the middle of the step (env_roads.py, build_stair), so what is walked on a
    # stair is the tops of the steps, not the line. The count of steps is built exactly as build_stair builds it.
    stairs_cs = []
    for n in "LMR":
        parts = []
        for kind, s0, s1, h0, h1 in profile_of(n, lanes[n][1][-1]):
            if kind != "stair":
                continue
            steps = max(1, int(round(abs(h1 - h0) / STAIR_RISER_M)))
            parts.append("new float[] { %sf, %sf, %sf, %sf, %d }" % (f(s0), f(s1), f(h0), f(h1), steps))
        stairs_cs.append("new float[][] { %s }" % ", ".join(parts))
    L += ["        // The stairs of each lane, in the order they are walked (2026-11-28). Stairs[lane][k] =",
          "        // { s0, s1, h0, h1, steps }: where the stair begins and ends on the lane (arc position in units), the",
          "        // height at its top and at its bottom, and how many steps it has. A step's top is the pitch line at the",
          "        // middle of the step (Tools/blender/env_roads.py, build_stair), so the surface walked on a stair is the",
          "        // tops of its steps, not the line: WorldMap.SurfaceHeight. Until 2026-11-28 a foot was put on the",
          "        // height of the nearest lane vertex, which on a stair is the line sampled every 0.8 m.",
          "        public static readonly float[][][] Stairs =",
          "        {",
          "            " + ",\n            ".join(stairs_cs) + ",",
          "        };",
          "    }", "}", ""]
    open(WLD, "w", encoding="utf-8", newline="\n").write("\n".join(L))

    # ---------------- JSON (UNITY world metres)
    def U(p, h): return [round(p[0] * S, 3), round(h, 3), round(p[1] * S, 3)]
    out = {"metres_per_unit": S, "coordinates": "Unity world: x = ux*S, z = uy*S, y = height. Blender: (bx,by,bz)=(-x,-z,y)",
           "road_width_m": ROAD_WIDTH_M, "stair_riser_m": STAIR_RISER_M, "lanes": {}, "nodes": [], "slots": [], "core": None,
           "court_radius_m": COURT_R_M, "court_path_m": COURT_PATH_M,
           "kinds": "flat: road of full width; stair: two flights with a landing (a flat between two stairs); court: inside the "
                    "forecourt round the core, a footpath of court_path_m instead of the road"}
    for n in "LMR":
        pts, cum, hs = lanes[n]
        segs = []
        for kind, s0, s1, h0, h1 in profile_of(n, cum[-1]):
            e = cum[-1] if s1 is None else s1
            a = [q for q, c in zip(pts, cum) if c >= s0 - 1e-6][0]
            b = [q for q, c in zip(pts, cum) if c >= e - 1e-6][0]
            segs.append({"kind": kind, "s0_m": round(s0 * S, 2), "s1_m": round(e * S, 2), "h0": h0, "h1": h1,
                         "run_m": round((e - s0) * S, 2), "pitch_deg": round(math.degrees(math.atan2(abs(h1 - h0), (e - s0) * S)), 1),
                         "start_xz": [round(a[0] * S, 2), round(a[1] * S, 2)], "end_xz": [round(b[0] * S, 2), round(b[1] * S, 2)]})
        out["lanes"][n] = {"length_m": round(cum[-1] * S, 2), "segments": segs,
                           "points_xyz": [U(p, h) for p, h in zip(pts, hs)], "arc_m": [round(c * S, 3) for c in cum]}
    for idx, nm, ln, s, h in nodes:
        pts, cum, hs = lanes[ln]
        j = max(i for i in range(len(cum)) if cum[i] <= s); j = min(j, len(pts) - 2)
        t = (s - cum[j]) / max(cum[j + 1] - cum[j], 1e-9)
        x = pts[j][0] + (pts[j + 1][0] - pts[j][0]) * t; y = pts[j][1] + (pts[j + 1][1] - pts[j][1]) * t
        yaw = math.degrees(math.atan2(pts[j + 1][0] - pts[j][0], pts[j + 1][1] - pts[j][1]))
        out["nodes"].append({"index": idx, "name": nm, "lane": ln, "s_u": s, "s_m": round(s * S, 2), "pos_xyz": U((x, y), h),
                             "travel_yaw_deg_unity": round(yaw, 1), "note": "gate faces travel direction (enemies walk through it)"})
    for i, ((x, y), h) in enumerate(zip(SLOTS, slot_h)):
        out["slots"].append({"index": i, "pos_xyz": U((x, y), h), "nearest_lane": slot_info[i][0], "dist_to_road_m": round(slot_info[i][1], 2)})
    out["core"] = {"pos_xyz": U(CORE, 0.5)}
    json.dump(out, open(os.path.join(ROOT, "AssetManifest", "world_layout.json"), "w", encoding="utf-8"), indent=1)

    # ---------------- diagrams
    W, H = 1500, 1000
    x0, x1, z0, z1 = -30.0, 30.0, -30.0, 26.0
    sx = W / (x1 - x0); sz = H / (z1 - z0)
    P = lambda x, z: ((x * S - x0) * sx, H - (z * S - z0) * sz)
    im = Image.new("RGB", (W, H), (28, 30, 36)); d = ImageDraw.Draw(im)
    for gx in range(-30, 31, 5):
        d.line([((gx - x0) * sx, 0), ((gx - x0) * sx, H)], fill=(48, 50, 58)); d.text(((gx - x0) * sx + 3, H - 14), "%dm" % gx, fill=(120, 120, 130))
    for gz in range(-30, 26, 5):
        yy = H - (gz - z0) * sz; d.line([(0, yy), (W, yy)], fill=(48, 50, 58)); d.text((3, yy - 12), "%dm" % gz, fill=(120, 120, 130))
    cols = {"L": (230, 120, 90), "M": (240, 220, 100), "R": (110, 200, 120)}
    qx, qy = P(*CORE)
    d.ellipse([qx - COURT_R_M * sx, qy - COURT_R_M * sz, qx + COURT_R_M * sx, qy + COURT_R_M * sz], outline=(200, 160, 90), width=2)   # the forecourt
    d.text((qx + COURT_R_M * sx * 0.72, qy - COURT_R_M * sz * 0.72), "forecourt %.2f m" % COURT_R_M, fill=(200, 160, 90))
    for n in "LMR":
        pts, cum, hs = lanes[n]
        prof = profile_of(n, cum[-1])

        def kind_at(c):
            for k, s0, s1, h0, h1 in prof:
                if c <= (cum[-1] if s1 is None else s1) + 1e-9:
                    return k
            return prof[-1][0]
        for i, (a, b, h) in enumerate(zip(pts, pts[1:], hs)):
            k = kind_at(cum[i])
            d.line([P(*a), P(*b)], fill=(255, 255, 255) if k == "stair" else cols[n], width=7 if k == "stair" else (2 if k == "court" else 5))
    for idx, nm, ln, s, h in nodes:
        pts, cum, hs = lanes[ln]
        j = max(i for i in range(len(cum)) if cum[i] <= s); j = min(j, len(pts) - 2)
        t = (s - cum[j]) / max(cum[j + 1] - cum[j], 1e-9)
        x = pts[j][0] + (pts[j + 1][0] - pts[j][0]) * t; y = pts[j][1] + (pts[j + 1][1] - pts[j][1]) * t
        px, py = P(x, y); d.rectangle([px - 9, py - 9, px + 9, py + 9], outline=(80, 220, 230), width=3)
        d.text((px + 12, py - 7), "%s s=%.1fm h=%.1f" % (nm, s * S, h), fill=(80, 220, 230))
    for i, ((x, y), h) in enumerate(zip(SLOTS, slot_h)):
        px, py = P(x, y); d.ellipse([px - 10, py - 10, px + 10, py + 10], outline=(240, 190, 90), width=3); d.text((px + 12, py - 7), "S%d h=%.1f" % (i, h), fill=(240, 190, 90))
    px, py = P(*CORE); d.ellipse([px - 16, py - 16, px + 16, py + 16], outline=(255, 255, 255), width=3); d.text((px + 18, py - 7), "CORE K", fill=(255, 255, 255))
    d.text((12, 8), "white thick = stair segments, coloured = flat. height in m.", fill=(200, 200, 200))
    os.makedirs(os.path.join(ROOT, "Docs", "img"), exist_ok=True)
    im.save(os.path.join(ROOT, "Docs", "img", "layout_topdown.png"))

    pr = Image.new("RGB", (1500, 520), (28, 30, 36)); dp = ImageDraw.Draw(pr)
    for n, col in cols.items():
        pts, cum, hs = lanes[n]
        dp.line([(40 + c * S * 11, 480 - h * 38) for c, h in zip(cum, hs)], fill=col, width=4)
        dp.text((40, 20 + 14 * "LMR".index(n)), "%s  length %.1f m" % (n, cum[-1] * S), fill=col)
    for hh in (0.5, 6.0, 8.0):
        dp.line([(40, 480 - hh * 38), (1460, 480 - hh * 38)], fill=(60, 62, 70)); dp.text((4, 474 - hh * 38), "%.1f" % hh, fill=(150, 150, 160))
    for idx, nm, ln, s, h in nodes:
        px = 40 + s * S * 11; dp.rectangle([px - 5, 480 - h * 38 - 20, px + 5, 480 - h * 38], outline=cols[ln]); dp.text((px - 8, 480 - h * 38 - 34), nm, fill=cols[ln])
    pr.save(os.path.join(ROOT, "Docs", "img", "layout_profile.png"))

    # ---------------- report
    for n in "LMR":
        print(n, "length %.1f m" % (lanes[n][1][-1] * S), "vertices", len(lanes[n][0]))
        for sg in out["lanes"][n]["segments"]:
            print("   ", sg["kind"], "%.1f-%.1f m" % (sg["s0_m"], sg["s1_m"]), "h %.1f->%.1f" % (sg["h0"], sg["h1"]), "run %.1f m" % sg["run_m"], "pitch %.1f deg" % sg["pitch_deg"])
    print("nodes:", "  ".join("%s s=%.1fm h=%.1f" % (nm, s * S, h) for _, nm, _, s, h in nodes))
    print("slots:", "  ".join("S%d h=%.1f road %.1fm(%s)" % (i, slot_h[i], slot_info[i][1], slot_info[i][0]) for i in range(len(SLOTS))))
    worst = min(math.dist((n_[0], n_[1]), sl) for n_ in [(0, 0)] for sl in SLOTS) if False else None
    gap = min(math.dist((x1_, y1_), (x2_, y2_)) for (x1_, y1_) in [(o["pos_xyz"][0] / S, o["pos_xyz"][2] / S) for o in out["nodes"]] for (x2_, y2_) in [(o["pos_xyz"][0] / S, o["pos_xyz"][2] / S) for o in out["nodes"]] if (x1_, y1_) != (x2_, y2_))
    print("min node-node distance %.1f m" % (gap * S))
    mind = min(math.dist((o["pos_xyz"][0] / S, o["pos_xyz"][2] / S), sl) for o in out["nodes"] for sl in SLOTS)
    print("min node-slot distance %.2f u (need > 1.5)" % mind)
    # A pad is 1.9 m round; a road is 2.5 m half wide and the footpath in the forecourt COURT_PATH_M / 2. Measured
    # across the lane at each of its samples (the lateral distance minus the half width), so that the end of a
    # stair is not taken for a road that runs on: the pad before the core stands 1.6 m below the M stair's foot.
    worst = None
    for sl in SLOTS:
        for n in "LMR":
            pts, cum, hs = lanes[n]
            c0 = next(s0 for k, s0, s1, h0, h1 in profile_of(n, cum[-1]) if k == "court")
            for i, (p, c) in enumerate(zip(pts, cum)):
                a, b = pts[max(0, i - 1)], pts[min(len(pts) - 1, i + 1)]
                tx, ty = b[0] - a[0], b[1] - a[1]
                l = math.hypot(tx, ty) or 1.0
                tx, ty = tx / l, ty / l
                dx, dy = sl[0] - p[0], sl[1] - p[1]
                if abs(dx * tx + dy * ty) > STEP_U / 2:
                    continue        # the pad is not beside this sample: the lane has ended or not reached it here
                free = (abs(dx * -ty + dy * tx) - (COURT_PATH_M / 2 if c >= c0 else ROAD_WIDTH_M / 2) / S) * S - 1.9
                if worst is None or free < worst[0]:
                    worst = (free, sl, n)
    print("closest pad edge to the edge of a road or footpath: %.2f m (slot %s, lane %s; need >= 0.3)" % worst)
    assert worst[0] >= 0.3 - 1e-6, "a pad would stand on a road"
    for idx, nm, ln, s, h in nodes:
        print("gate %s: %5.1f m from the core along the lane, %5.1f m straight, h %.2f" % (
            nm, (lanes[ln][1][-1] - s) * S, math.dist(point_at(lanes[ln][0], lanes[ln][1], s), CORE) * S, h))


if __name__ == "__main__":
    main()
