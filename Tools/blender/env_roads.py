"""ENV_Roads: the three enemy lanes as real geometry, built from AssetManifest/world_layout.json.

World placement: authored IN PLACE (origin = world origin). Blender <-> Unity: (bx,by,bz) = (-ux,-uz,uy).
Flat segments : paver slab ribbon + stone kerbs + gold centre inlay.
Stair segments: stepped treads straddling the pitch line, cheek walls, bronze handrails.
Court segments (2026-11-27): inside the forecourt round the core, a footpath along the lane instead of the road.
UV0 is (metres along the road, metres across) so the paver texture runs along the lane.

Run: BS_ROOT=<repo> blender -b --factory-startup --python Tools/blender/env_roads.py
"""
import json, math, os, sys
# BS_ROOT may be left out: the repository root is then taken from this file's own place (the folder name holds
# characters that a console can turn into mojibake, so passing it as an argument is best avoided).
ROOT = os.environ.get("BS_ROOT") or os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
os.environ["BS_ROOT"] = ROOT
sys.path.insert(0, os.path.join(ROOT, "Tools", "blender"))
import bpy
import bmesh
import bs_export, bs_materials as bm_, bs_render

ROOT = os.environ["BS_ROOT"]
J = json.load(open(os.path.join(ROOT, "AssetManifest", "world_layout.json"), encoding="utf-8"))
W = J["road_width_m"]
RISER = J["stair_riser_m"]
SLAB = 0.45
KERB_W, KERB_H = 0.18, 0.14


def B(ux, uy, uz):
    """Unity (x,y,z) -> Blender."""
    return (-ux, -uz, uy)


class MeshBuilder:
    """Collects quads per material role, with explicit UVs; flushes to ONE object with several material slots."""
    def __init__(self, name):
        self.name = name
        self.roles = []
        self.verts = []
        self.faces = []      # (vert indices, role index, uvs)

    def v(self, p):
        self.verts.append(p)
        return len(self.verts) - 1

    def role(self, r):
        if r not in self.roles:
            self.roles.append(r)
        return self.roles.index(r)

    def quad(self, a, b, c, d, role, uv=None):
        """a,b,c,d are Blender-space points, counter-clockwise seen from outside."""
        ia, ib, ic, id_ = self.v(a), self.v(b), self.v(c), self.v(d)
        self.faces.append(((ia, ib, ic, id_), self.role(role), uv))

    def build(self):
        me = bpy.data.meshes.new(self.name)
        me.from_pydata(self.verts, [], [tuple(reversed(f[0])) for f in self.faces])
        me.update()
        uvl = me.uv_layers.new(name="UVMap")
        for poly, (idx, ri, uv) in zip(me.polygons, self.faces):  # vertices were reversed above: UV list is reversed to match
            uv = list(reversed(uv)) if uv else uv
            poly.material_index = ri
            poly.use_smooth = False
            if uv:
                for li, l in enumerate(poly.loop_indices):
                    uvl.data[l].uv = uv[li]
        for r in self.roles:
            me.materials.append(bm_.get(r))
        ob = bpy.data.objects.new(self.name, me)
        bpy.context.collection.objects.link(ob)
        return ob


def lane_frames(lane):
    """Per vertex: centre (unity xyz), unit left-normal in the xz plane, along-distance (m)."""
    pts = lane["points_xyz"]
    arc = lane["arc_m"]
    out = []
    n = len(pts)
    for i in range(n):
        a = pts[max(0, i - 1)]; b = pts[min(n - 1, i + 1)]
        tx, tz = b[0] - a[0], b[2] - a[2]
        l = math.hypot(tx, tz) or 1.0
        tx, tz = tx / l, tz / l
        out.append({"p": pts[i], "t": (tx, tz), "n": (-tz, tx), "s": arc[i]})
    return out


def lerp(a, b, t):
    return a + (b - a) * t


def sample(frames, s):
    """Interpolated frame at arc length s."""
    if s <= frames[0]["s"]:
        return frames[0]
    for i in range(1, len(frames)):
        if s <= frames[i]["s"] + 1e-9:
            f0, f1 = frames[i - 1], frames[i]
            t = (s - f0["s"]) / max(f1["s"] - f0["s"], 1e-9)
            p = [lerp(f0["p"][k], f1["p"][k], t) for k in range(3)]
            tx, tz = lerp(f0["t"][0], f1["t"][0], t), lerp(f0["t"][1], f1["t"][1], t)
            l = math.hypot(tx, tz) or 1.0
            tx, tz = tx / l, tz / l
            return {"p": p, "t": (tx, tz), "n": (-tz, tx), "s": s}
    return frames[-1]


def at(fr, lateral, y):
    """Unity point at lateral offset (m, +left) from frame centre and absolute height y."""
    return (fr["p"][0] + fr["n"][0] * lateral, y, fr["p"][2] + fr["n"][1] * lateral)


def seg_height(seg, s):
    t = (s - seg["s0_m"]) / max(seg["s1_m"] - seg["s0_m"], 1e-9)
    return seg["h0"] + (seg["h1"] - seg["h0"]) * min(max(t, 0.0), 1.0)


def build_flat(mb, frames, seg, step=0.5, kerb=True):
    s0, s1 = seg["s0_m"], seg["s1_m"]
    n = max(1, int(round((s1 - s0) / step)))
    ss = [s0 + (s1 - s0) * i / n for i in range(n + 1)]
    fr = [sample(frames, s) for s in ss]
    hw = W / 2
    kw = KERB_W if kerb else 0.0
    kh = KERB_H if kerb else 0.0
    for i in range(n):
        a, b = fr[i], fr[i + 1]
        ha, hb = seg_height(seg, ss[i]), seg_height(seg, ss[i + 1])
        u0, u1 = ss[i], ss[i + 1]
        # top (BS_Stone), UV = (along, across). Without a kerb (kw=0) this spans the full width: the road
        # simply blends into the plaza/platform surface instead of carrying a raised rim across it.
        mb.quad(B(*at(a, hw - kw, ha)), B(*at(b, hw - kw, hb)), B(*at(b, -hw + kw, hb)), B(*at(a, -hw + kw, ha)),
                "BS_Stone", [(u0, hw - kw), (u1, hw - kw), (u1, -hw + kw), (u0, -hw + kw)])
        # `kerb=False` drops only the kerb top and its inner face. The outer wall below belongs to the slab, not
        # to the kerb: a plaza-level road top sits 3 cm above the plaza (0.50 vs 0.47) and the wall is what closes
        # that step. An early `if not kerb: continue` here used to drop it and left the road an open sheet
        # (a grey gutter along the edge in the Player).
        for sgn in (1, -1):
            o, i_ = sgn * hw, sgn * (hw - KERB_W)
            if kerb:
                # no centre inlay: a 6 cm gold strip reads as a thin pale line across the plaza (rejected procedural-line style)
                # kerb top and inner face use BS_Stone (same as the road surface): BS_StoneTrim's white marble
                # against the bluish road reads as a glowing scratch line across the whole plaza in top-down shots
                mb.quad(B(*at(a, o, ha + KERB_H)), B(*at(b, o, hb + KERB_H)), B(*at(b, i_, hb + KERB_H)), B(*at(a, i_, ha + KERB_H)),
                        "BS_Stone", [(u0, 0), (u1, 0), (u1, KERB_W), (u0, KERB_W)]) if sgn > 0 else \
                mb.quad(B(*at(a, i_, ha + KERB_H)), B(*at(b, i_, hb + KERB_H)), B(*at(b, o, hb + KERB_H)), B(*at(a, o, ha + KERB_H)),
                        "BS_Stone", [(u0, 0), (u1, 0), (u1, KERB_W), (u0, KERB_W)])
                # kerb inner face (toward road)
                if sgn > 0:
                    mb.quad(B(*at(a, i_, ha + KERB_H)), B(*at(b, i_, hb + KERB_H)), B(*at(b, i_, hb)), B(*at(a, i_, ha)),
                            "BS_Stone", [(u0, 0), (u1, 0), (u1, KERB_H), (u0, KERB_H)])
                else:
                    mb.quad(B(*at(a, i_, ha)), B(*at(b, i_, hb)), B(*at(b, i_, hb + KERB_H)), B(*at(a, i_, ha + KERB_H)),
                            "BS_Stone", [(u0, 0), (u1, 0), (u1, KERB_H), (u0, KERB_H)])
            # outer wall down to slab bottom; its top is the kerb top with a kerb, the road surface without one
            if sgn > 0:
                mb.quad(B(*at(a, o, ha - SLAB)), B(*at(b, o, hb - SLAB)), B(*at(b, o, hb + kh)), B(*at(a, o, ha + kh)),
                        "BS_StoneBase", [(u0, 0), (u1, 0), (u1, SLAB + kh), (u0, SLAB + kh)])
            else:
                mb.quad(B(*at(a, o, ha + kh)), B(*at(b, o, hb + kh)), B(*at(b, o, hb - SLAB)), B(*at(a, o, ha - SLAB)),
                        "BS_StoneBase", [(u0, 0), (u1, 0), (u1, SLAB + kh), (u0, SLAB + kh)])
    return fr


def build_path(mb, frames, seg, rise=0.02, step=0.5):
    """The forecourt (2026-11-27). Inside the gold ring round the core the three roads would run into one another
    and into the guard pad that stands before the core, so the road of full width stops there and a footpath follows
    the lane instead: COURT_PATH_M wide, `rise` proud of the plaza like its inlay, closed by two thin faces.
    Units walk along it exactly as along a road: it is the rules lane (Tools/py/layout.py). The three paths overlap
    where the lanes meet at the core, so each is given its own rise: coplanar tops would flicker there."""
    s0, s1 = seg["s0_m"], seg["s1_m"]
    n = max(1, int(round((s1 - s0) / step)))
    ss = [s0 + (s1 - s0) * i / n for i in range(n + 1)]
    fr = [sample(frames, s) for s in ss]
    hw = J.get("court_path_m", 2.4) / 2
    for i in range(n):
        a, b = fr[i], fr[i + 1]
        ha, hb = seg_height(seg, ss[i]) + rise, seg_height(seg, ss[i + 1]) + rise
        la, lb = seg_height(seg, ss[i]), seg_height(seg, ss[i + 1])
        u0, u1 = ss[i], ss[i + 1]
        mb.quad(B(*at(a, hw, ha)), B(*at(b, hw, hb)), B(*at(b, -hw, hb)), B(*at(a, -hw, ha)),
                "BS_Stone", [(u0, hw), (u1, hw), (u1, -hw), (u0, -hw)])
        mb.quad(B(*at(a, hw, ha)), B(*at(b, hw, hb)), B(*at(b, hw, lb)), B(*at(a, hw, la)),
                "BS_Stone", [(u0, rise), (u1, rise), (u1, 0), (u0, 0)])
        mb.quad(B(*at(a, -hw, la)), B(*at(b, -hw, lb)), B(*at(b, -hw, hb)), B(*at(a, -hw, ha)),
                "BS_Stone", [(u0, 0), (u1, 0), (u1, rise), (u0, rise)])


def build_stair(mb, frames, seg):
    s0, s1 = seg["s0_m"], seg["s1_m"]
    rise = abs(seg["h1"] - seg["h0"])
    nsteps = max(1, int(round(rise / RISER)))
    riser = rise / nsteps
    run = s1 - s0
    tread = run / nsteps
    hw = W / 2
    cheek = 0.35
    down = seg["h1"] < seg["h0"]
    for k in range(nsteps):
        sa, sb = s0 + tread * k, s0 + tread * (k + 1)
        # tread top height straddles the pitch line: use the height at the tread MIDPOINT
        hm = seg_height(seg, (sa + sb) / 2)
        a, b = sample(frames, sa), sample(frames, sb)
        # previous tread height for the riser face
        hp = seg_height(seg, sa - tread / 2) if k > 0 else seg_height(seg, sa) + (riser / 2 if down else -riser / 2)
        # tread
        mb.quad(B(*at(a, hw, hm)), B(*at(b, hw, hm)), B(*at(b, -hw, hm)), B(*at(a, -hw, hm)),
                "BS_Stone", [(sa, hw), (sb, hw), (sb, -hw), (sa, -hw)])
        # riser face at the start of the tread (between hp and hm)
        lo, hi = (hm, hp) if down else (hp, hm)
        if abs(hi - lo) > 1e-4:
            if down:
                mb.quad(B(*at(a, -hw, hm)), B(*at(a, hw, hm)), B(*at(a, hw, hp)), B(*at(a, -hw, hp)),
                        "BS_StoneTrim", [(0, hm), (W, hm), (W, hp), (0, hp)])
            else:
                mb.quad(B(*at(a, hw, hp)), B(*at(a, -hw, hp)), B(*at(a, -hw, hm)), B(*at(a, hw, hm)),
                        "BS_StoneTrim", [(0, hp), (W, hp), (W, hm), (0, hm)])
    # cheek walls: stepped-top stone masses on both sides, with a sloped cap line (pitch line + 0.95 m)
    n = nsteps
    for sgn in (1, -1):
        for k in range(n):
            sa, sb = s0 + tread * k, s0 + tread * (k + 1)
            a, b = sample(frames, sa), sample(frames, sb)
            ha = seg_height(seg, sa) + 0.95
            hb = seg_height(seg, sb) + 0.95
            base = min(seg["h0"], seg["h1"]) - SLAB
            o, i_ = sgn * (hw + cheek), sgn * hw
            # inner face
            if sgn > 0:
                mb.quad(B(*at(a, i_, base)), B(*at(b, i_, base)), B(*at(b, i_, hb)), B(*at(a, i_, ha)), "BS_StoneBase", [(sa, base), (sb, base), (sb, hb), (sa, ha)])
                # cap: BS_StoneBase (not BS_StoneTrim) so the sloped cheek-top line doesn't glow white against the stone below
                mb.quad(B(*at(a, i_, ha)), B(*at(b, i_, hb)), B(*at(b, o, hb)), B(*at(a, o, ha)), "BS_StoneBase", [(sa, 0), (sb, 0), (sb, cheek), (sa, cheek)])
                mb.quad(B(*at(a, o, ha)), B(*at(b, o, hb)), B(*at(b, o, base)), B(*at(a, o, base)), "BS_StoneBase", [(sa, ha), (sb, hb), (sb, base), (sa, base)])
            else:
                mb.quad(B(*at(a, i_, ha)), B(*at(b, i_, hb)), B(*at(b, i_, base)), B(*at(a, i_, base)), "BS_StoneBase", [(sa, ha), (sb, hb), (sb, base), (sa, base)])
                mb.quad(B(*at(a, o, ha)), B(*at(b, o, hb)), B(*at(b, i_, hb)), B(*at(a, i_, ha)), "BS_StoneBase", [(sa, 0), (sb, 0), (sb, cheek), (sa, cheek)])
                mb.quad(B(*at(a, o, base)), B(*at(b, o, base)), B(*at(b, o, hb)), B(*at(a, o, ha)), "BS_StoneBase", [(sa, base), (sb, base), (sb, hb), (sa, ha)])
    return nsteps, riser, tread


def build_landing(mb, rail_mb, frames, seg):
    """The flat piece between two flights of one stair (2026-11-26): the road surface without a kerb, cheek walls
    as high as the flights' (surface + 0.95 m) so that the handrail runs on without a step, and the rail itself.
    A landing built as an ordinary flat road (kerb of KERB_H, rail 0.95 m above nothing) left the rail floating."""
    build_flat(mb, frames, seg, kerb=False)
    s0, s1, h = seg["s0_m"], seg["s1_m"], seg["h0"]
    hw, cheek = W / 2, 0.35
    base, top = h - SLAB, h + 0.95
    n = 2
    ss = [s0 + (s1 - s0) * i / n for i in range(n + 1)]
    for sgn in (1, -1):
        o, i_ = sgn * (hw + cheek), sgn * hw
        for k in range(n):
            a, b = sample(frames, ss[k]), sample(frames, ss[k + 1])
            sa, sb = ss[k], ss[k + 1]
            if sgn > 0:
                mb.quad(B(*at(a, i_, base)), B(*at(b, i_, base)), B(*at(b, i_, top)), B(*at(a, i_, top)), "BS_StoneBase", [(sa, base), (sb, base), (sb, top), (sa, top)])
                mb.quad(B(*at(a, i_, top)), B(*at(b, i_, top)), B(*at(b, o, top)), B(*at(a, o, top)), "BS_StoneBase", [(sa, 0), (sb, 0), (sb, cheek), (sa, cheek)])
                mb.quad(B(*at(a, o, top)), B(*at(b, o, top)), B(*at(b, o, base)), B(*at(a, o, base)), "BS_StoneBase", [(sa, top), (sb, top), (sb, base), (sa, base)])
            else:
                mb.quad(B(*at(a, i_, top)), B(*at(b, i_, top)), B(*at(b, i_, base)), B(*at(a, i_, base)), "BS_StoneBase", [(sa, top), (sb, top), (sb, base), (sa, base)])
                mb.quad(B(*at(a, o, top)), B(*at(b, o, top)), B(*at(b, i_, top)), B(*at(a, i_, top)), "BS_StoneBase", [(sa, 0), (sb, 0), (sb, cheek), (sa, cheek)])
                mb.quad(B(*at(a, o, base)), B(*at(b, o, base)), B(*at(b, o, top)), B(*at(a, o, top)), "BS_StoneBase", [(sa, base), (sb, base), (sb, top), (sa, top)])
    handrails(rail_mb, rail_mb, frames, seg)


def handrails(rail_mb, post_mb, frames, seg, step=1.0):
    """Round bronze rail on both cheek tops: a tube along the pitch line + posts every `step` m."""
    s0, s1 = seg["s0_m"], seg["s1_m"]
    n = max(2, int(round((s1 - s0) / step)))
    hw = W / 2 + 0.175
    RAIL_H = 0.85   # top rail height above the post base: a real handrail, not the old 0.90 m truss
    for sgn in (1, -1):
        prev = None
        for i in range(n + 1):
            s = s0 + (s1 - s0) * i / n
            fr = sample(frames, s)
            base_h = seg_height(seg, s) + 0.95
            h = base_h + RAIL_H
            p = B(*at(fr, sgn * hw, h))
            if prev:
                tube(rail_mb, prev, p, 0.09, "BS_Bronze", seg=10)
            prev = p
            base = B(*at(fr, sgn * hw, base_h))
            tube(post_mb, base, p, 0.07, "BS_Bronze", seg=10)
            ball = (p[0], p[1], p[2] + 0.05)
            sphere(post_mb, ball, 0.1, "BS_Gold")


def tube(mb, a, b, r, role, seg=6):
    """Prism tube between two Blender-space points."""
    ax, ay, az = a; bx, by, bz = b
    d = (bx - ax, by - ay, bz - az)
    L = math.sqrt(sum(c * c for c in d)) or 1e-6
    d = tuple(c / L for c in d)
    ref = (0, 0, 1) if abs(d[2]) < 0.9 else (1, 0, 0)
    u = (d[1] * ref[2] - d[2] * ref[1], d[2] * ref[0] - d[0] * ref[2], d[0] * ref[1] - d[1] * ref[0])
    ul = math.sqrt(sum(c * c for c in u)); u = tuple(c / ul for c in u)
    v = (d[1] * u[2] - d[2] * u[1], d[2] * u[0] - d[0] * u[2], d[0] * u[1] - d[1] * u[0])
    ring_a, ring_b = [], []
    for i in range(seg):
        t = 2 * math.pi * i / seg
        off = tuple(r * (math.cos(t) * u[k] + math.sin(t) * v[k]) for k in range(3))
        ring_a.append(tuple(a[k] + off[k] for k in range(3)))
        ring_b.append(tuple(b[k] + off[k] for k in range(3)))
    for i in range(seg):
        j = (i + 1) % seg
        mb.quad(ring_a[i], ring_a[j], ring_b[j], ring_b[i], role,
                [(0, i / seg), (0, (i + 1) / seg), (L, (i + 1) / seg), (L, i / seg)])


def sphere(mb, c, r, role):
    cx, cy, cz = c
    n, m = 6, 4
    for j in range(m):
        t0, t1 = math.pi * j / m, math.pi * (j + 1) / m
        for i in range(n):
            p0, p1 = 2 * math.pi * i / n, 2 * math.pi * (i + 1) / n
            def P(t, p):
                return (cx + r * math.sin(t) * math.cos(p), cy + r * math.sin(t) * math.sin(p), cz + r * math.cos(t))
            mb.quad(P(t0, p0), P(t0, p1), P(t1, p1), P(t1, p0), role, [(0, 0), (1, 0), (1, 1), (0, 1)])


def main(reset=True, export=True):
    """reset=False keeps the current scene (used when composing modules for a QC render)."""
    if reset:
        bpy.ops.wm.read_factory_settings(use_empty=True)
    bs_export.setup_scene_units()
    objs = []
    stats = []
    for lname in "LMR":
        lane = J["lanes"][lname]
        frames = lane_frames(lane)
        mb = MeshBuilder("Road_" + lname)
        rails = MeshBuilder("Rail_" + lname)
        segs = lane["segments"]
        for si, seg in enumerate(segs):
            if seg["kind"] == "court":
                # Inside the forecourt round the core (2026-11-27): the footpath that follows the lane (build_path).
                build_path(mb, frames, seg, rise=0.02 + 0.004 * "LMR".index(lname))
                stats.append("%s court path: %.2f m, %.1f m wide" % (lname, seg["s1_m"] - seg["s0_m"], J.get("court_path_m", 2.4)))
            elif seg["kind"] == "flat":
                # A landing (2026-11-26): a flat piece between two flights of one stair. It gets no kerb, or the
                # handrail would step at each end of it, and the handrails run across it, so that the rail is continuous.
                landing = 0 < si < len(segs) - 1 and segs[si - 1]["kind"] == "stair" and segs[si + 1]["kind"] == "stair"
                if landing:
                    build_landing(mb, rails, frames, seg)
                    stats.append("%s landing: %.2f m at h %.2f" % (lname, seg["s1_m"] - seg["s0_m"], seg["h0"]))
                else:
                    # flat segments resting on the plaza (h ~0.5) blend into it with no raised kerb; a kerb only
                    # makes sense on wing/terrace decks and bridges, where the road is the outer edge of a platform
                    on_plaza = seg["h0"] <= 0.6 and seg["h1"] <= 0.6
                    build_flat(mb, frames, seg, kerb=not on_plaza)
            else:
                ns, riser, tread = build_stair(mb, frames, seg)
                handrails(rails, rails, frames, seg)
                stats.append("%s stair: %d steps, riser %.3f m, tread %.3f m (pitch %.1f deg)" % (lname, ns, riser, tread, seg["pitch_deg"]))
        objs.append(mb.build())
        objs.append(rails.build())
    for n in J["nodes"]:
        e = bpy.data.objects.new("Node_" + n["name"], None)
        bpy.context.collection.objects.link(e)
        e.location = B(*n["pos_xyz"])
        e.rotation_euler = (0, 0, -math.radians(n["travel_yaw_deg_unity"]))   # yaw about Blender Z (mirrored)
        objs.append(e)
    tri = 0
    for ob in objs:
        if ob.type == "MESH":
            ob.data.calc_loop_triangles()
            tri += len(ob.data.loop_triangles)
    print("[ENV_Roads] tris =", tri)
    for s in stats:
        print("[ENV_Roads]", s)
    if export:
        blend = os.path.join(ROOT, "ArtSource", "Blender", "ENV_Roads.blend")
        bpy.ops.wm.save_as_mainfile(filepath=blend)
        bs_export.export_fbx(os.path.join(ROOT, "UnityProject", "Assets", "_Game", "Resources", "Models", "Env", "ENV_Roads.fbx"), objects=objs)
    return objs


if __name__ == "__main__":
    objs = main()
    # Evidence folders are write-once: point BS_ROADS_EVIDENCE at a new folder to keep an earlier QC render.
    # A relative name is taken from the repository root (given raw to the renderer it lands on the drive root).
    _ev = os.environ.get("BS_ROADS_EVIDENCE")
    out = os.path.join(ROOT, _ev) if _ev and not os.path.isabs(_ev) else (_ev or os.path.join(ROOT, "Evidence", "art", "ENV_Roads"))
    bs_render.render_views(out, "roads", focus=(0, 0, 3), size=26.0, views=("top", "hero34"), proxy=False,
                           engine=os.environ.get("BS_ENGINE", "BLENDER_EEVEE"))
