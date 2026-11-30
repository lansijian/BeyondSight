"""Cross-section probe at the three stair landings (2026-11-26).

WorldBuilder.Dress (UnityProject/Assets/_Game/Runtime/Boot/WorldBuilder.cs) stands a short lantern post beside the
landing of each stair, 3.15 m from the lane centre and 0.2 m under the walking surface. Whether that post stands on
something depends on the environment modules, and frames taken from the game camera did not settle it (the post on
the inner side of the left stair coincided with the handrail from every angle that was tried). So this measures the
geometry instead: at each landing it walks a line across the stair, from 6 m outside the road on one side to 6 m on
the other, and casts a ray straight down in every environment module, printing what it hits.

Read-only. It opens the .blend files as they are, changes nothing and saves nothing. Output goes to stdout only.
Run: D:\\blender\\blender.exe -b --factory-startup --python-exit-code 1 --python Tools/blender/landing_probe.py
"""
import math
import os
import sys

ROOT = os.environ.get("BS_ROOT") or os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
sys.path.insert(0, os.path.join(ROOT, "Tools", "py"))

import types  # noqa: E402
import bpy  # noqa: E402
from mathutils import Vector  # noqa: E402

# layout.py imports PIL for its drawings, which it only uses in main(); Blender's Python has no PIL.
_pil = types.ModuleType("PIL")
_pil.Image = _pil.ImageDraw = None
sys.modules["PIL"] = _pil
import layout as ly  # noqa: E402

S = ly.S
LAT = float(os.environ.get("BS_PROBE_LAT", "3.15"))    # the lantern's lateral offset, as in WorldBuilder.Dress
LANDINGS = (("L", 13.5), ("M", 8.5), ("R", 13.5))        # rules arc length of each landing's centre
MODULES = ("ENV_Roads", "ENV_Islands", "ENV_Temple", "ENV_Far")
FROM, TO, STEP = -6.0, 6.0, 0.25


def lane(n):
    pts = ly.resample(ly.catmull(ly.LANES[n]), ly.STEP_U)
    return pts, ly.arclen(pts)


def at(n, s):
    """Unity world position of the lane at rules arc length s: (x, z) in metres and the walking height."""
    pts, cum = lane(n)
    for i in range(1, len(pts)):
        if s <= cum[i]:
            t = (s - cum[i - 1]) / (cum[i] - cum[i - 1])
            return ((pts[i - 1][0] + (pts[i][0] - pts[i - 1][0]) * t) * S,
                    (pts[i - 1][1] + (pts[i][1] - pts[i - 1][1]) * t) * S, ly.height_at(n, s, cum[-1]))
    raise SystemExit("s beyond the end of lane " + n)


def heading(n, p, s):
    """Horizontal travel direction at s, from the point at s to the point 0.3 units on (as WorldBuilder does)."""
    q = at(n, s + 0.3)
    dx, dz = q[0] - p[0], q[1] - p[1]
    m = math.hypot(dx, dz)
    return dx / m, dz / m


def cast(dg, x, z):
    """Top surface at Unity (x, z): ray from 30 m up, straight down. Returns (height, object, material) or None.

    Scene.ray_cast reports the face's index and its matrix, not its material; the material is read from the face.
    """
    origin = Vector((-x, -z, 30.0))                       # Blender (bx, by, bz) = (-x, -z, y)
    hit, loc, _nor, idx, obj, _matrix = bpy.context.scene.ray_cast(dg, origin, Vector((0.0, 0.0, -1.0)))
    if not hit or obj is None or obj.type != "MESH":
        return None if not hit else (loc.z, obj.name, "-")
    oname, mname = obj.name, "-"
    me = obj.data
    if idx < len(me.polygons) and me.materials:
        slot = me.polygons[idx].material_index
        if slot < len(me.materials) and me.materials[slot] is not None:
            mname = me.materials[slot].name
    return loc.z, oname, mname


def main():
    blend_dir = os.path.join(ROOT, "ArtSource", "Blender")
    probes = []                                           # (lane, lateral, x, z)
    info = {}
    for n, s in LANDINGS:
        p = at(n, s)
        dx, dz = heading(n, p, s)
        side = (dz, -dx)                                  # WorldBuilder: right of the travel direction
        info[n] = (p, (dx, dz), side)
        lat = FROM
        while lat <= TO + 1e-9:
            probes.append((n, round(lat, 2), p[0] + side[0] * lat, p[1] + side[1] * lat))
            lat += STEP
    for n, s in LANDINGS:
        p, d, side = info[n]
        print("[PROBE] lane %s landing s=%.1f: lane centre x=%.2f z=%.2f surface=%.2f  travel=(%.2f,%.2f)  right=(%.2f,%.2f)"
              % (n, s, p[0], p[1], p[2], d[0], d[1], side[0], side[1]))
        for sign, word in ((1, "right of travel"), (-1, "left of travel")):
            print("[PROBE]   lantern post %+d (%s): x=%.2f z=%.2f base=%.2f"
                  % (sign, word, p[0] + side[0] * LAT * sign, p[1] + side[1] * LAT * sign, p[2] - 0.2))

    hits = {}                                             # (lane, lateral, module) -> (height, object, material)
    present = []
    for m in MODULES:
        path = os.path.join(blend_dir, m + ".blend")
        if not os.path.isfile(path):
            print("[PROBE] module %s: no .blend, skipped" % m)
            continue
        bpy.ops.wm.open_mainfile(filepath=path)
        dg = bpy.context.evaluated_depsgraph_get()
        present.append(m)
        for n, lat, x, z in probes:
            r = cast(dg, x, z)
            if r is not None:
                hits[(n, lat, m)] = r
    print("[PROBE] modules opened: " + ", ".join(present))
    print("[PROBE] columns: lateral offset from the lane centre in metres (negative = left of travel); one column per")
    print("[PROBE]          module: height hit (object/material). '-' = nothing above the floor of the probe.")

    def fmt(n, lat, m):
        r = hits.get((n, lat, m))
        return "%6.2f %s/%s" % r if r else "-"

    for n, s in LANDINGS:
        p = info[n][0]
        print("[PROBE] ---- lane %s landing, surface at the lane centre %.2f m; lantern base would be %.2f m" % (n, p[2], p[2] - 0.2))
        lat = FROM
        while lat <= TO + 1e-9:
            lat = round(lat, 2)
            row = "  ".join("%s: %s" % (m, fmt(n, lat, m)) for m in present)
            mark = "  <== lantern" if abs(abs(lat) - LAT) < STEP / 2 else ""
            print("[PROBE] %6.2f | %s%s" % (lat, row, mark))
            lat += STEP


if __name__ == "__main__":
    main()
