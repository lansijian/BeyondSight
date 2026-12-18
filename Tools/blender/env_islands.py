"""ENV_Islands: ground under the roads. Plaza (core altar), two wing platforms, stair masses, slot terraces, temple stage.

Authored in WORLD position; Unity places at (0,0,0). Blender<->Unity: (bx,by,bz)=(-ux,-uz,uy).
Shapes come from AssetManifest/world_layout.json so they follow the rules lanes.

Run: BS_ROOT=<repo> blender -b --factory-startup --python Tools/blender/env_islands.py
"""
import json, math, os, random, sys
# BS_ROOT may be left out: the repository root is then taken from this file's own place (the folder name holds
# characters that a console can turn into mojibake, so passing it as an argument is best avoided).
ROOT = os.environ.get("BS_ROOT") or os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
os.environ["BS_ROOT"] = ROOT
sys.path.insert(0, os.path.join(ROOT, "Tools", "blender"))
import bpy
import bs_export, bs_materials as bm_, bs_render

J = json.load(open(os.path.join(ROOT, "AssetManifest", "world_layout.json"), encoding="utf-8"))
CORE = J["core"]["pos_xyz"]


def B(ux, uy, uz):
    return (-ux, -uz, uy)


class MB:
    def __init__(self, name):
        self.name, self.roles, self.verts, self.faces = name, [], [], []

    def v(self, p):
        self.verts.append(p); return len(self.verts) - 1

    def role(self, r):
        if r not in self.roles: self.roles.append(r)
        return self.roles.index(r)

    def quad(self, a, b, c, d, role, uv):
        self.faces.append(((self.v(a), self.v(b), self.v(c), self.v(d)), self.role(role), uv))

    def tri(self, a, b, c, role, uv):
        self.faces.append(((self.v(a), self.v(b), self.v(c)), self.role(role), uv))

    def build(self, smooth=False):
        me = bpy.data.meshes.new(self.name)
        me.from_pydata(self.verts, [], [tuple(reversed(f[0])) for f in self.faces]); me.update()
        uvl = me.uv_layers.new(name="UVMap")
        for poly, (idx, ri, uv) in zip(me.polygons, self.faces):  # vertices were reversed above: UV list is reversed to match
            uv = list(reversed(uv)) if uv else uv
            poly.material_index = ri; poly.use_smooth = smooth
            for li, l in enumerate(poly.loop_indices):
                uvl.data[l].uv = uv[li]
        for r in self.roles: me.materials.append(bm_.get(r))
        ob = bpy.data.objects.new(self.name, me); bpy.context.collection.objects.link(ob)
        return ob


def norm_poly(pts):
    """Make polygon counter-clockwise in the (unity x, unity z) plane."""
    a = sum(pts[i][0] * pts[(i + 1) % len(pts)][1] - pts[(i + 1) % len(pts)][0] * pts[i][1] for i in range(len(pts)))
    return pts if a > 0 else pts[::-1]


def rim_offsets(poly, d):
    """Offset a CCW closed polygon outward by d (miter), in the plane."""
    n = len(poly); out = []
    for i in range(n):
        p0, p1, p2 = poly[i - 1], poly[i], poly[(i + 1) % n]
        e1 = (p1[0] - p0[0], p1[1] - p0[1]); e2 = (p2[0] - p1[0], p2[1] - p1[1])
        l1 = math.hypot(*e1) or 1; l2 = math.hypot(*e2) or 1
        n1 = (e1[1] / l1, -e1[0] / l1); n2 = (e2[1] / l2, -e2[0] / l2)   # outward for CCW
        mx, mz = n1[0] + n2[0], n1[1] + n2[1]; ml = math.hypot(mx, mz) or 1
        k = d / max(0.35, (mx * n1[0] + mz * n1[1]) / ml)
        out.append((p1[0] + mx / ml * k, p1[1] + mz / ml * k))
    return out


def triangulate_poly(poly):
    """Ear-clip a simple (possibly concave) polygon via bmesh. Returns list of (i,j,k) index triples into poly."""
    import bmesh
    bm = bmesh.new()
    vs = [bm.verts.new((p[0], p[1], 0.0)) for p in poly]
    bm.faces.new(vs)
    res = bmesh.ops.triangulate(bm, faces=bm.faces[:], quad_method="BEAUTY", ngon_method="EAR_CLIP")
    idx = {v: i for i, v in enumerate(vs)}
    tris = []
    for f in res["faces"]:
        t = [idx[v] for v in f.verts]
        # keep CCW in the (x,z) plane
        a, b, c = poly[t[0]], poly[t[1]], poly[t[2]]
        if (b[0] - a[0]) * (c[1] - a[1]) - (b[1] - a[1]) * (c[0] - a[0]) < 0:
            t = [t[0], t[2], t[1]]
        tris.append(tuple(t))
    bm.free()
    return tris


def slab(mb, poly, h_top, thick, top_role, side_role, bevel=0.12, uv_scale=1.0, lip=0.12, band=0.20):
    """Closed slab: top (ear-clipped, concave-safe), bevelled rim ring, an edge moulding, vertical wall down by `thick`.

    The moulding is the reference's terrace edge: a stone lip standing out `lip`, a bronze band `band` tall under
    it, then the plain wall. Until 2026-11-25 the wall ran straight down from the bevel and every platform read as
    a raw slab. lip = 0 gives the old shape.
    """
    poly = norm_poly(poly)
    n = len(poly)
    inner = rim_offsets(poly, -bevel)
    for (i, j, k) in triangulate_poly(inner):
        # triangulate_poly returns CCW; MB.build() reverses every face, so feed CW here to end up facing UP
        mb.tri(B(inner[i][0], h_top, inner[i][1]), B(inner[k][0], h_top, inner[k][1]), B(inner[j][0], h_top, inner[j][1]), top_role,
               [inner[i], inner[k], inner[j]])
    out = rim_offsets(poly, lip) if lip > 0.0 else None
    y0 = h_top - bevel              # foot of the bevel = top of the moulding
    y1 = y0 - band                  # foot of the bronze band = top of the plain wall
    for i in range(n):
        j = (i + 1) % n
        a, b = poly[i], poly[j]
        mb.quad(B(inner[i][0], h_top, inner[i][1]), B(inner[j][0], h_top, inner[j][1]), B(b[0], h_top - bevel, b[1]), B(a[0], h_top - bevel, a[1]),
                "BS_StoneTrim", [(0, 0), (1, 0), (1, bevel), (0, bevel)])
        L = math.dist(a, b)
        if out is None:
            mb.quad(B(a[0], h_top - bevel, a[1]), B(b[0], h_top - bevel, b[1]), B(b[0], h_top - thick, b[1]), B(a[0], h_top - thick, a[1]),
                    side_role, [(0, h_top - bevel), (L, h_top - bevel), (L, h_top - thick), (0, h_top - thick)])
            continue
        oa, ob = out[i], out[j]
        # up-facing strips run inner-a, inner-b, outer-b, outer-a (as ring_band); vertical ones a-top, b-top, b-bottom,
        # a-bottom (as the old wall); down-facing is the up order reversed.
        mb.quad(B(a[0], y0, a[1]), B(b[0], y0, b[1]), B(ob[0], y0, ob[1]), B(oa[0], y0, oa[1]), "BS_StoneTrim",
                [(0, 0), (L, 0), (L, lip), (0, lip)])
        mb.quad(B(oa[0], y0, oa[1]), B(ob[0], y0, ob[1]), B(ob[0], y1, ob[1]), B(oa[0], y1, oa[1]), "BS_Bronze",
                [(0, y0), (L, y0), (L, y1), (0, y1)])
        mb.quad(B(oa[0], y1, oa[1]), B(ob[0], y1, ob[1]), B(b[0], y1, b[1]), B(a[0], y1, a[1]), "BS_StoneBase",
                [(0, 0), (L, 0), (L, lip), (0, lip)])
        mb.quad(B(a[0], y1, a[1]), B(b[0], y1, b[1]), B(b[0], h_top - thick, b[1]), B(a[0], h_top - thick, a[1]),
                side_role, [(0, y1), (L, y1), (L, h_top - thick), (0, h_top - thick)])
    return poly


def plinth(mb, poly, y_bottom, lip=0.18, height=0.6, role="BS_StoneTrim"):
    """Stone plinth around the foot of a slab's wall: stands out `lip`, `height` tall, open underneath."""
    poly = norm_poly(poly)
    n = len(poly)
    out = rim_offsets(poly, lip)
    yt = y_bottom + height
    for i in range(n):
        j = (i + 1) % n
        a, b, oa, ob = poly[i], poly[j], out[i], out[j]
        L = math.dist(a, b)
        mb.quad(B(a[0], yt, a[1]), B(b[0], yt, b[1]), B(ob[0], yt, ob[1]), B(oa[0], yt, oa[1]), "BS_StoneTrim", [(0, 0), (L, 0), (L, lip), (0, lip)])
        mb.quad(B(oa[0], yt, oa[1]), B(ob[0], yt, ob[1]), B(ob[0], y_bottom, ob[1]), B(oa[0], y_bottom, oa[1]), role,
                [(0, yt), (L, yt), (L, y_bottom), (0, y_bottom)])
        mb.quad(B(oa[0], y_bottom, oa[1]), B(ob[0], y_bottom, ob[1]), B(b[0], y_bottom, b[1]), B(a[0], y_bottom, a[1]), "BS_StoneBase",
                [(0, 0), (L, 0), (L, lip), (0, lip)])


def disc_poly(cx, cz, r, n=64):
    return [(cx + r * math.cos(2 * math.pi * i / n), cz + r * math.sin(2 * math.pi * i / n)) for i in range(n)]


def kidney_poly(lane_pts, margin, upto_s):
    """Outline around a polyline portion (CCW): offset both sides by `margin`, round the ends."""
    pts = [(p[0], p[2]) for p, s in zip(lane_pts["points_xyz"], lane_pts["arc_m"]) if s <= upto_s]
    left, right = [], []
    for i, p in enumerate(pts):
        a = pts[max(0, i - 1)]; b = pts[min(len(pts) - 1, i + 1)]
        tx, tz = b[0] - a[0], b[1] - a[1]; l = math.hypot(tx, tz) or 1; tx, tz = tx / l, tz / l
        left.append((p[0] - tz * margin, p[1] + tx * margin)); right.append((p[0] + tz * margin, p[1] - tx * margin))
    # end caps (semi-circles)
    def cap(p, t, sgn, m=margin, k=8):
        out = []
        for i in range(1, k):
            ang = math.pi * i / k
            c, s = math.cos(ang), math.sin(ang)
            nx, nz = -t[1], t[0]
            out.append((p[0] + sgn * (t[0] * s * m) + nx * c * m, p[1] + sgn * (t[1] * s * m) + nz * c * m))
        return out
    t_end = (pts[-1][0] - pts[-2][0], pts[-1][1] - pts[-2][1]); l = math.hypot(*t_end); t_end = (t_end[0] / l, t_end[1] / l)
    t_start = (pts[1][0] - pts[0][0], pts[1][1] - pts[0][1]); l = math.hypot(*t_start); t_start = (t_start[0] / l, t_start[1] / l)
    poly = list(right) + cap(pts[-1], t_end, +1)[::-1][::-1] + list(reversed(left)) + cap(pts[0], t_start, -1)
    return poly


def rock_under(mb, poly, h_top, depth, seed, role="BS_Rock", rings=6):
    """Hanging rock cone under a platform: rings shrink toward the centroid, noise displaced, deterministic."""
    rnd = random.Random(seed)
    poly = norm_poly(poly)
    cx = sum(p[0] for p in poly) / len(poly); cz = sum(p[1] for p in poly) / len(poly)
    n = len(poly)
    prev = [(p[0], h_top - 0.6, p[1]) for p in poly]
    tip = (cx + rnd.uniform(-1, 1), h_top - depth, cz + rnd.uniform(-1, 1))
    for r in range(1, rings + 1):
        t = r / rings
        shrink = (1 - t) ** 0.8
        cur = []
        for i, p in enumerate(poly):
            nx = cx + (p[0] - cx) * shrink * (0.88 + 0.24 * rnd.random())
            nz = cz + (p[1] - cz) * shrink * (0.88 + 0.24 * rnd.random())
            ny = h_top - 0.6 - (depth - 0.6) * (t ** 1.15) + rnd.uniform(-0.5, 0.5) * (1 - t)
            cur.append((nx, ny, nz))
        for i in range(n):
            j = (i + 1) % n
            mb.quad(B(*prev[i]), B(*prev[j]), B(*cur[j]), B(*cur[i]), role,
                    [(prev[i][0] + prev[i][2] * 0.3, prev[i][1]), (prev[j][0] + prev[j][2] * 0.3, prev[j][1]),
                     (cur[j][0] + cur[j][2] * 0.3, cur[j][1]), (cur[i][0] + cur[i][2] * 0.3, cur[i][1])])
        prev = cur
    for i in range(n):
        j = (i + 1) % n
        mb.tri(B(*prev[i]), B(*prev[j]), B(*tip), role, [(0, 0), (1, 0), (0.5, 1)])


def ring_band(mb, cx, cz, h, r_in, r_out, role, n=96, dy=0.0):
    """Flat annulus facing UP (MB.build() reverses every face, so the quad is listed clockwise from above)."""
    for i in range(n):
        a0, a1 = 2 * math.pi * i / n, 2 * math.pi * (i + 1) / n
        p = lambda r, a: B(cx + r * math.cos(a), h + dy, cz + r * math.sin(a))
        mb.quad(p(r_in, a0), p(r_in, a1), p(r_out, a1), p(r_out, a0), role, [(r_in, a0 * r_in), (r_in, a1 * r_in), (r_out, a1 * r_out), (r_out, a0 * r_out)])


# The landing between the two flights of a stair (2026-11-26), in metres. The stair's solid is only 0.4 m wider than
# its cheek walls, so a post stood on that strip hung 0.14 m over the drop and its head stayed under the wall top:
# from the game camera the two posts on the plaza side of the side stairs were hidden behind the far wall
# (Tools/blender/landing_probe.py, Evidence/Q50_landing_*). So each landing gets a paved ledge each side, wide
# enough for a post on a plinth, with the same stone lip and bronze band as the terrace edges.
LANDING = dict(overhang=0.4,      # how far a ledge runs past each end of the landing (the ledges run its whole length)
               inner=2.3,         # starts inside the cheek wall (2.5-2.85), so no seam shows against the solid
               outer=5.0,         # outer edge of a ledge, from the lane centre
               lantern=3.9,       # plinth centre, from the lane centre
               mid_shift=0.5,     # the middle stair's posts stand this far down the lane, clear of the slot terraces
               plinth=0.4,        # half of the plinth's side
               plinth_h=0.6,
               base=-2.0)         # the stair solid's underside


def lane_frame(lane, s_m):
    """Point and horizontal unit tangent of a lane at arc length s_m, from the layout's lane points (the same
    piecewise-linear lane the stair masses are built on)."""
    pts, arc = lane["points_xyz"], lane["arc_m"]
    i = 1
    while i < len(pts) - 1 and s_m > arc[i]:
        i += 1
    t = (s_m - arc[i - 1]) / (arc[i] - arc[i - 1])
    p = [pts[i - 1][k] + (pts[i][k] - pts[i - 1][k]) * t for k in range(3)]
    a, b = pts[max(0, i - 1)], pts[min(len(pts) - 1, i + 1)]
    tx, tz = b[0] - a[0], b[2] - a[2]
    l = math.hypot(tx, tz) or 1.0
    return p, (tx / l, tz / l)


def landings(lane):
    """The flat pieces between two flights of one lane."""
    segs = lane["segments"]
    return [sg for k, sg in enumerate(segs)
            if sg["kind"] == "flat" and 0 < k < len(segs) - 1 and segs[k - 1]["kind"] == "stair" and segs[k + 1]["kind"] == "stair"]


def build_landing(m_ledge, m_plinth, lane, seg, lname, mid):
    """Ledges, plinths and lantern anchors of one landing. Returns [(anchor name, x, y, z)] at the plinth tops.

    The ledges run the whole length of the landing (2026-11-27: the landings are 4.0 and 4.8 m long since the inner
    rift gates moved onto them; the first version was 1.6 m), plus LANDING["overhang"] at each end."""
    s_c, h = (seg["s0_m"] + seg["s1_m"]) / 2.0, seg["h0"]
    top = h - 0.2 + 0.01                 # 1 cm over the solid's top: coplanar faces would flicker
    s_lantern = s_c + (LANDING["mid_shift"] if mid else 0.0)
    out = []
    for tag, sg in (("a", 1), ("b", -1)):
        def at(s_m, lat):
            p, t = lane_frame(lane, s_m)
            return (p[0] + sg * -t[1] * lat, p[2] + sg * t[0] * lat)
        a = (seg["s1_m"] - seg["s0_m"]) / 2.0 + LANDING["overhang"]
        ledge = [at(s_c - a, LANDING["inner"]), at(s_c + a, LANDING["inner"]), at(s_c + a, LANDING["outer"]), at(s_c - a, LANDING["outer"])]
        slab(m_ledge, ledge, top, top - LANDING["base"], "BS_Stone", "BS_StoneBase", bevel=0.06, lip=0.06, band=0.12)
        q = LANDING["plinth"]
        plinth_poly = [at(s_lantern - q, LANDING["lantern"] - q), at(s_lantern + q, LANDING["lantern"] - q),
                       at(s_lantern + q, LANDING["lantern"] + q), at(s_lantern - q, LANDING["lantern"] + q)]
        y = top + LANDING["plinth_h"]
        slab(m_plinth, plinth_poly, y, LANDING["plinth_h"] + 0.1, "BS_StoneTrim", "BS_StoneBase", bevel=0.05, lip=0.08, band=0.10)
        x, z = at(s_lantern, LANDING["lantern"])
        out.append(("LandingLantern_%s_%s" % (lname, tag), x, y, z))
    return out


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bs_export.setup_scene_units()
    objs = []
    cx, cz = CORE[0], CORE[2]

    # ---------------- PLAZA
    # The ground the lanes cross is a shade darker than they are (2026-11-26): plaza, wings and stage are BS_StoneField,
    # the roads stay BS_Stone. Until then both were BS_Stone, and in the game frame a lane could not be told from the
    # platform it lay on. Thin edge lines were tried before and rejected (env_roads.py: they read as scratches).
    m = MB("Plaza")
    R = 15.5
    top = 0.47        # 3 cm below the road tops (0.5): no coplanar z-fighting where lanes cross the plaza
    slab(m, disc_poly(cx, cz, R), top, 1.4, "BS_StoneField", "BS_StoneBase", bevel=0.18)
    # concentric inlay rings (flush, 6 mm) and stone bands
    for r_in, r_out, role in [(4.4, 4.6, "BS_Gold"), (4.6, 5.6, "BS_StoneTrim"), (8.6, 8.75, "BS_Gold"), (11.0, 11.8, "BS_StoneTrim"),
                              (11.8, 11.95, "BS_Gold"), (14.2, 14.4, "BS_Gold"), (14.4, 15.1, "BS_StoneTrim")]:
        ring_band(m, cx, cz, top, r_in, r_out, role, dy=0.006)
    # Twelve short metallic markers break up the broad altar ring and point toward the three approach lanes.
    for k in range(12):
        a = math.radians(k * 30.0)
        da = math.radians(0.7)
        r0, r1 = 4.78, 5.40
        p0 = (cx + r0 * math.cos(a - da), cz + r0 * math.sin(a - da))
        p1 = (cx + r1 * math.cos(a - da), cz + r1 * math.sin(a - da))
        p2 = (cx + r1 * math.cos(a + da), cz + r1 * math.sin(a + da))
        p3 = (cx + r0 * math.cos(a + da), cz + r0 * math.sin(a + da))
        m.quad(B(p0[0], top + 0.013, p0[1]), B(p1[0], top + 0.013, p1[1]),
               B(p2[0], top + 0.013, p2[1]), B(p3[0], top + 0.013, p3[1]),
               "BS_Gold", [(0, 0), (1, 0), (1, 1), (0, 1)])
    # Two wide dark bands (REF01's platform is ringed by wide bands of a darker stone; ours had hairlines only).
    for r_in, r_out in [(6.6, 8.2), (9.3, 10.6)]:
        ring_band(m, cx, cz, top, r_in, r_out, "BS_StoneBand", dy=0.005)
    # radial seams removed: 7 cm procedural lines read as thin pale scratches in the Unity frame (rejected style)
    objs.append(m.build())
    ru = MB("Plaza_Rock")
    rock_under(ru, disc_poly(cx, cz, R * 0.98, 40), top - 1.4, 16.0, 11, rings=7)
    objs.append(ru.build())

    # ---------------- WINGS (h = 6 plateau, from the spawn to the start of the stair)
    OUTL = json.load(open(os.path.join(ROOT, "AssetManifest", "env_outlines.json"), encoding="utf-8"))
    wings = {}
    for lname, seed in (("L", 21), ("R", 22)):
        poly = [tuple(p) for p in OUTL[lname]]
        m = MB("Wing_" + lname)
        poly = slab(m, poly, 6.0, 1.6, "BS_StoneField", "BS_StoneBase", bevel=0.15)
        objs.append(m.build())
        ru = MB("Wing_" + lname + "_Rock")
        rock_under(ru, poly, 6.0 - 1.6, 12.0, seed, rings=6)
        objs.append(ru.build())
        wings[lname] = poly

    # ---------------- TEMPLE STAGE (h = 8)
    mid = J["lanes"]["M"]
    z0 = mid["points_xyz"][0][2]
    sx0, sx1, sz0, sz1 = -13.0, 13.0, z0 - 3.0, z0 + 11.0
    stage = [(sx0, sz0), (sx0, sz1), (sx1, sz1), (sx1, sz0)]
    m = MB("TempleStage")
    slab(m, stage, 8.0, 2.0, "BS_StoneField", "BS_StoneBase", bevel=0.2)
    objs.append(m.build())
    ru = MB("TempleStage_Rock")
    rock_under(ru, [(x * 0.98, z) for x, z in [(sx0, sz0), (sx0 * 0.7, (sz0 + sz1) / 2), (sx0, sz1), (0, sz1 + 1.5), (sx1, sz1), (sx1 * 0.7, (sz0 + sz1) / 2), (sx1, sz0), (0, sz0 - 1.0)]],
               6.0, 20.0, 31, rings=7)
    objs.append(ru.build())

    # ---------------- STAIR MASSES (solid stone under each stair + cheeks), following the pitch line
    for lname in "LMR":
        lane = J["lanes"][lname]
        sts = [s for s in lane["segments"] if s["kind"] == "stair"]
        # From the start of the first flight to the end of the last one: a landing between two flights (2026-11-26)
        # is part of the same solid. Taking only the first flight left a gap in the mass under the landing.
        pts = [(p, a) for p, a in zip(lane["points_xyz"], lane["arc_m"]) if sts[0]["s0_m"] - 0.3 <= a <= sts[-1]["s1_m"] + 0.3]
        m = MB("StairMass_" + lname)
        hw = 2.5 + 0.35 + 0.6
        base = 0.5 - 2.5
        for i in range(len(pts) - 1):
            (p0, s0_), (p1, s1_) = pts[i], pts[i + 1]
            def side(p, i0, sg):
                a = pts[max(0, i0 - 1)][0]; b = pts[min(len(pts) - 1, i0 + 1)][0]
                tx, tz = b[0] - a[0], b[2] - a[2]; l = math.hypot(tx, tz) or 1; tx, tz = tx / l, tz / l
                return (p[0] + sg * -tz * hw, p[2] + sg * tx * hw)
            l0, l1 = side(p0, i, 1), side(p1, i + 1, 1)
            r0, r1 = side(p0, i, -1), side(p1, i + 1, -1)
            h0, h1 = p0[1] - 0.2, p1[1] - 0.2        # top of the mass: just under the treads
            L = s1_ - s0_
            # underside + two flanks (the treads/cheeks above are drawn by ENV_Roads)
            m.quad(B(l0[0], h0, l0[1]), B(l1[0], h1, l1[1]), B(l1[0], base, l1[1]), B(l0[0], base, l0[1]), "BS_StoneBase", [(s0_, h0), (s1_, h1), (s1_, base), (s0_, base)])
            m.quad(B(r1[0], h1, r1[1]), B(r0[0], h0, r0[1]), B(r0[0], base, r0[1]), B(r1[0], base, r1[1]), "BS_StoneBase", [(s1_, h1), (s0_, h0), (s0_, base), (s1_, base)])
            m.quad(B(r0[0], h0, r0[1]), B(l0[0], h0, l0[1]), B(l1[0], h1, l1[1]), B(r1[0], h1, r1[1]), "BS_StoneBase", [(0, s0_), (hw * 2, s0_), (hw * 2, s1_), (0, s1_)])
            m.quad(B(l0[0], base, l0[1]), B(r0[0], base, r0[1]), B(r1[0], base, r1[1]), B(l1[0], base, l1[1]), "BS_StoneBase", [(0, 0), (1, 0), (1, 1), (0, 1)])
        objs.append(m.build())

    # ---------------- LANDING LEDGES (one each side of every landing) with a plinth and a lantern anchor on each
    anchors = []
    for lname in "LMR":
        lane = J["lanes"][lname]
        for seg in landings(lane):
            m_ledge, m_plinth = MB("Landing_" + lname), MB("LandingPlinth_" + lname)
            found = build_landing(m_ledge, m_plinth, lane, seg, lname, mid=(lname == "M"))
            for nm, x, y, z in found:
                print("[ENV_Islands] %s at x=%.2f y=%.2f z=%.2f" % (nm, x, y, z))
            anchors += found
            objs.append(m_ledge.build())
            objs.append(m_plinth.build())
    # The game stands the post on the anchor (WorldBuilder.Dress); the anchor is exported with the module.
    for nm, x, y, z in anchors:
        e = bpy.data.objects.new(nm, None); bpy.context.collection.objects.link(e); e.location = B(x, y, z); objs.append(e)

    # ---------------- SLOT TERRACES S2,S3 (h = 5.3) and pads S1,S5 on the plaza, S0,S4 on the wings
    for sl in J["slots"]:
        x, h, z = sl["pos_xyz"]
        if sl["index"] in (2, 3):
            m = MB("Terrace_S%d" % sl["index"])
            slab(m, disc_poly(x, z, 3.2, 28), h, 3.0, "BS_Stone", "BS_StoneBase", bevel=0.14)
            plinth(m, disc_poly(x, z, 3.2, 28), h - 3.0)     # a drum 3 m tall needs a foot as well as a lip
            objs.append(m.build())
            ru = MB("Terrace_S%d_Rock" % sl["index"])
            rock_under(ru, disc_poly(x, z, 3.1, 14), h - 3.0, 7.0, 40 + sl["index"], rings=4)
            objs.append(ru.build())
        e = bpy.data.objects.new("Slot_%d" % sl["index"], None); bpy.context.collection.objects.link(e)
        e.location = B(x, h, z); objs.append(e)
    e = bpy.data.objects.new("Core_Anchor", None); bpy.context.collection.objects.link(e); e.location = B(*CORE); objs.append(e)
    for k in range(12):
        a = math.radians(k * 30)
        e = bpy.data.objects.new("Lantern_%02d" % k, None); bpy.context.collection.objects.link(e)
        e.location = B(cx + 14.7 * math.cos(a), 0.5, cz + 14.7 * math.sin(a)); objs.append(e)

    tri = 0
    for ob in objs:
        if ob.type == "MESH":
            ob.data.calc_loop_triangles(); tri += len(ob.data.loop_triangles)
    print("[ENV_Islands] tris =", tri, "objects =", len([o for o in objs if o.type == 'MESH']))
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(ROOT, "ArtSource", "Blender", "ENV_Islands.blend"))
    bs_export.export_fbx(os.path.join(ROOT, "UnityProject", "Assets", "_Game", "Resources", "Models", "Env", "ENV_Islands.fbx"), objects=objs)
    return objs


if __name__ == "__main__":
    main()
    import env_roads
    env_roads.main(reset=False, export=False)   # QC only: roads must be in the render, not in the ENV_Islands FBX
    # Evidence folders are write-once: a new pass names a new folder (relative names are taken from the repository root).
    _ev = os.environ.get("BS_ISLANDS_EVIDENCE")
    out = os.path.join(ROOT, _ev) if _ev and not os.path.isabs(_ev) else (_ev or os.path.join(ROOT, "Evidence", "art", "ENV_Islands"))
    bs_render.render_views(out, "islands", focus=(0, 0, 3), size=26.0, views=("top", "hero34"), proxy=False,
                           engine=os.environ.get("BS_ENGINE", "BLENDER_EEVEE"))
    # GAME CAMERA render: Unity pos (0,26,-52) -> look (0,4,6), vertical FOV 44. Blender (bx,by,bz)=(-ux,-uz,uy).
    import mathutils
    sc = bpy.context.scene
    cd = bpy.data.cameras.new("GameCam"); cam = bpy.data.objects.new("GameCam", cd); bpy.context.collection.objects.link(cam)
    cd.sensor_fit = "VERTICAL"; cd.angle = math.radians(44.0); cd.clip_end = 600
    cam.location = (0.0, 52.0, 26.0)
    d = mathutils.Vector((0.0, -6.0, 4.0)) - mathutils.Vector(cam.location)
    cam.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()
    sc.camera = cam
    sc.render.resolution_x, sc.render.resolution_y = 1280, 720
    sc.render.filepath = os.path.join(out, "islands_gamecam.jpg")
    bpy.ops.render.render(write_still=True)
    print("[RENDER]", sc.render.filepath)
