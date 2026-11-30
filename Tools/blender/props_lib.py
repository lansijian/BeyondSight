"""props_lib - shared builders for the PRP_* environment props (BeyondSight).

Does NOT modify bs_*.py. Same conventions: 1 unit = 1 m, Z up, front = -Y, UV0 in metres (box projection),
material names only from material_table.json.

Design: a Builder accumulates geometry chunks. Each primitive is made in a temp bmesh (so inset/bevel stay
local), transformed by an optional 4x4 `xf` (rotation+translation only, never scale/mirror), bevelled, and
appended. build() makes ONE multi-material mesh, box-UVs it in metres, smooths by angle.

`edge_role` assigns the bevel chamfer faces to a second material (e.g. bronze body with BS_Gold edge
highlights, stone with a lighter trim edge). That is the deliberate, non-random "edge wear" of the pass.

Local ornament frame (see `frame`): local +X = outward normal of the wall, +Y = tangent (CCW), +Z = up.
Ornaments are authored with thickness along X so they can be stuck on any wall with one matrix.
"""
import math
import os
import sys

ROOT = os.environ["BS_ROOT"]
_BL = os.path.join(ROOT, "Tools", "blender")
if _BL not in sys.path:
    sys.path.insert(0, _BL)

import bpy
import bmesh
from mathutils import Vector, Matrix

import bs_materials as bmat
import bs_uv
import bs_export
import bs_render
import bs_model as M

I4 = Matrix.Identity(4)


# ----------------------------------------------------------------------------------------------- matrices
def T(x=0.0, y=0.0, z=0.0):
    return Matrix.Translation((x, y, z))


def RX(d):
    return Matrix.Rotation(math.radians(d), 4, "X")


def RY(d):
    return Matrix.Rotation(math.radians(d), 4, "Y")


def RZ(d):
    return Matrix.Rotation(math.radians(d), 4, "Z")


def frame(x, y, z, yaw):
    """Wall frame: origin (x,y,z); local +X points at world angle `yaw` (deg) in the XY plane."""
    return T(x, y, z) @ RZ(yaw)


def polar(r, deg):
    a = math.radians(deg)
    return r * math.cos(a), r * math.sin(a)


def octagon_frames(apothem, z, start_deg=0.0, n=8):
    """Frames sitting on the faces of a regular n-gon (flats facing start_deg + k*360/n)."""
    out = []
    for k in range(n):
        a = start_deg + 360.0 * k / n
        x, y = polar(apothem, a)
        out.append((k, a, frame(x, y, z, a)))
    return out


def rect_profile(thick, width):
    return [(-thick / 2, -width / 2), (thick / 2, -width / 2), (thick / 2, width / 2), (-thick / 2, width / 2)]


def circ_profile(r, n=6):
    return [(r * math.cos(2 * math.pi * i / n), r * math.sin(2 * math.pi * i / n)) for i in range(n)]


def bezier(p0, p1, p2, p3, n=12):
    out = []
    p0, p1, p2, p3 = [Vector(p) for p in (p0, p1, p2, p3)]
    for i in range(n + 1):
        t = i / n
        a = (1 - t) ** 3
        b = 3 * (1 - t) ** 2 * t
        c = 3 * (1 - t) * t * t
        d = t ** 3
        out.append(p0 * a + p1 * b + p2 * c + p3 * d)
    return out


def circle_path(R, n=32, plane="xy", start_deg=0.0, arc_deg=360.0, center=(0, 0, 0)):
    pts = []
    closed = abs(arc_deg - 360.0) < 1e-6
    cnt = n if closed else n + 1
    for i in range(cnt):
        a = math.radians(start_deg + arc_deg * i / n)
        c, s = R * math.cos(a), R * math.sin(a)
        if plane == "xy":
            p = (c, s, 0)
        elif plane == "xz":
            p = (c, 0, s)
        else:
            p = (0, c, s)
        pts.append(Vector((p[0] + center[0], p[1] + center[1], p[2] + center[2])))
    return pts, closed


# ------------------------------------------------------------------------------------------------ builder
class Builder:
    def __init__(self, name):
        self.name = name
        self.V = []
        self.F = []
        self.MI = []
        self.slots = []
        self.parts = 0
        self.cur = "misc"
        self.tally = {}
        self.bev_min = 0.0          # boxes whose smallest side is below this get no bevel (tri budget)

    def tag(self, name):
        """Name the following primitives for the per-category triangle report."""
        self.cur = name

    def report(self):
        tot = sum(self.tally.values())
        rows = sorted(self.tally.items(), key=lambda kv: -kv[1])
        print("[TALLY %s] total tris=%d  " % (self.name, tot) + "  ".join("%s=%d" % kv for kv in rows))

    # ---------------------------------------------------------------- internals
    def slot(self, role):
        if role not in self.slots:
            self.slots.append(role)
        return self.slots.index(role)

    def _commit(self, t, local_roles, xf, bev, bseg, angle, closed, edge_local=None):
        if xf is not None and xf != I4:
            bmesh.ops.transform(t, matrix=xf, verts=t.verts[:])
        if closed:
            try:
                bmesh.ops.recalc_face_normals(t, faces=t.faces[:])
            except Exception:
                pass
        if bev > 0:
            lim = math.radians(angle)
            edges = [e for e in t.edges if len(e.link_faces) == 2 and e.calc_face_angle(0.0) > lim]
            if edges:
                kw = dict(geom=edges, offset=bev, offset_type="OFFSET", segments=bseg, profile=0.5,
                          affect="EDGES", clamp_overlap=True, loop_slide=True)
                if edge_local is not None:
                    kw["material"] = edge_local
                bmesh.ops.bevel(t, **kw)
        slot_map = [self.slot(r) for r in local_roles]
        t.verts.index_update()
        base = len(self.V)
        for v in t.verts:
            self.V.append((v.co.x, v.co.y, v.co.z))
        for f in t.faces:
            if f.calc_area() < 1e-9:
                continue
            self.F.append([base + vv.index for vv in f.verts])
            self.tally[self.cur] = self.tally.get(self.cur, 0) + max(len(f.verts) - 2, 0)
            mi = f.material_index
            self.MI.append(slot_map[mi if 0 <= mi < len(slot_map) else 0])
        self.parts += 1
        t.free()

    @staticmethod
    def _roles(role, edge_role, extra=()):
        lr = [role]
        for r in extra:
            if r not in lr:
                lr.append(r)
        e = None
        if edge_role is not None:
            if edge_role not in lr:
                lr.append(edge_role)
            e = lr.index(edge_role)
        return lr, e

    # ---------------------------------------------------------------- primitives
    def box(self, role, size, xf=I4, bev=0.012, edge_role=None, bseg=1, panels=None, panel_role=None,
            angle=30.0, cull=()):
        """Centred box. panels={'+x':(inset_thickness, depth)}: depth<0 recesses, >0 raises (local axes).
        cull=('-z', ...) deletes those faces (hidden contact faces) to save triangles."""
        lr, e = self._roles(role, edge_role, (panel_role,) if panel_role else ())
        if (min(size) < 0.055 and not panels) or min(size) < self.bev_min:
            bev = 0.0
        t = bmesh.new()
        bmesh.ops.create_cube(t, size=1.0)
        bmesh.ops.scale(t, vec=Vector(size), verts=t.verts[:])
        for d in cull:
            axis = {"x": 0, "y": 1, "z": 2}[d[1]]
            sgn = 1.0 if d[0] == "+" else -1.0
            fs = [f for f in t.faces if f.normal[axis] * sgn > 0.9]
            bmesh.ops.delete(t, geom=fs, context="FACES_ONLY")
        if panels:
            for d, (th, dp) in panels.items():
                axis = {"x": 0, "y": 1, "z": 2}[d[1]]
                sgn = 1.0 if d[0] == "+" else -1.0
                fs = [f for f in t.faces if f.normal[axis] * sgn > 0.9]
                if not fs:
                    continue
                f = fs[0]
                lim = 0.45 * min(ed.calc_length() for ed in f.edges)
                bmesh.ops.inset_region(t, faces=[f], thickness=min(th, lim), depth=dp, use_even_offset=True)
                if panel_role:
                    f.material_index = lr.index(panel_role)
        self._commit(t, lr, xf, bev, bseg, angle, not cull, e)

    def prism(self, role, poly, z0, z1, xf=I4, bev=0.0, edge_role=None, bseg=1, angle=30.0):
        """Extrude a 2D polygon (XY, CCW) from z0 to z1."""
        lr, e = self._roles(role, edge_role)
        t = bmesh.new()
        n = len(poly)
        b = [t.verts.new((p[0], p[1], z0)) for p in poly]
        u = [t.verts.new((p[0], p[1], z1)) for p in poly]
        t.faces.new(list(reversed(b)))
        t.faces.new(u)
        for i in range(n):
            j = (i + 1) % n
            t.faces.new((b[i], b[j], u[j], u[i]))
        self._commit(t, lr, xf, bev, bseg, angle, True, e)

    def plate(self, role, poly_yz, x0, x1, xf=I4, bev=0.0, edge_role=None, bseg=1, angle=30.0):
        """Wall ornament: polygon in local (Y,Z), extruded along local X from x0 to x1."""
        lr, e = self._roles(role, edge_role)
        t = bmesh.new()
        n = len(poly_yz)
        a = [t.verts.new((x0, p[0], p[1])) for p in poly_yz]
        c = [t.verts.new((x1, p[0], p[1])) for p in poly_yz]
        t.faces.new(list(reversed(a)))
        t.faces.new(c)
        for i in range(n):
            j = (i + 1) % n
            t.faces.new((a[i], a[j], c[j], c[i]))
        self._commit(t, lr, xf, bev, bseg, angle, True, e)

    def lathe(self, role, profile, seg=16, rot=0.0, xf=I4, closed=True, bev=0.0, edge_role=None, bseg=1,
              angle=30.0, recalc=True):
        """Surface of revolution about local Z. profile = [(r, z), ...] bottom to top."""
        lr, e = self._roles(role, edge_role)
        t = bmesh.new()
        rows = []
        for (r, z) in profile:
            if r < 1e-6:
                rows.append([t.verts.new((0, 0, z))] * seg)
            else:
                rows.append([t.verts.new((r * math.cos(math.radians(rot) + 2 * math.pi * j / seg),
                                          r * math.sin(math.radians(rot) + 2 * math.pi * j / seg), z))
                             for j in range(seg)])
        for i in range(len(profile) - 1):
            for j in range(seg):
                k = (j + 1) % seg
                a, b, c, d = rows[i][j], rows[i][k], rows[i + 1][k], rows[i + 1][j]
                vs = []
                for v in (a, b, c, d):
                    if v not in vs:
                        vs.append(v)
                if len(vs) >= 3:
                    try:
                        t.faces.new(vs)
                    except ValueError:
                        pass
        if closed:
            if profile[0][0] > 1e-6:
                t.faces.new(list(reversed(rows[0])))
            if profile[-1][0] > 1e-6:
                t.faces.new(rows[-1])
        self._commit(t, lr, xf, bev, bseg, angle, closed and recalc, e)

    def sweep(self, role, path, profile, up=(0, 0, 1), closed_path=False, scales=None, caps=True, xf=I4,
              bev=0.0, edge_role=None, bseg=1, angle=30.0, closed_shell=True):
        """Sweep a 2D `profile` (u along N, v along B) along `path`. N = `up` projected on the normal plane."""
        lr, e = self._roles(role, edge_role)
        t = bmesh.new()
        n = len(path)
        up = Vector(up)
        P = [Vector(p) for p in path]
        rings = []
        for i in range(n):
            if closed_path:
                tan = P[(i + 1) % n] - P[(i - 1) % n]
            else:
                tan = P[min(i + 1, n - 1)] - P[max(i - 1, 0)]
            tan.normalize()
            nrm = up - tan * up.dot(tan)
            if nrm.length < 1e-5:
                nrm = Vector((1, 0, 0)) if abs(tan.x) < 0.9 else Vector((0, 1, 0))
                nrm = nrm - tan * nrm.dot(tan)
            nrm.normalize()
            bn = tan.cross(nrm)
            s = 1.0 if scales is None else scales[i]
            rings.append([t.verts.new(P[i] + nrm * (pu * s) + bn * (pv * s)) for (pu, pv) in profile])
        m = len(profile)
        last = n if closed_path else n - 1
        for i in range(last):
            i2 = (i + 1) % n
            for j in range(m):
                k = (j + 1) % m
                try:
                    t.faces.new((rings[i][j], rings[i][k], rings[i2][k], rings[i2][j]))
                except ValueError:
                    pass
        if caps and not closed_path:
            t.faces.new(list(reversed(rings[0])))
            t.faces.new(rings[-1])
        self._commit(t, lr, xf, bev, bseg, angle, closed_shell, e)

    # ---------------------------------------------------------------- convenience shapes
    def dome(self, role, r, h, xf=I4, seg=8, rings=2, rz=1.0):
        prof = [(r, 0.0)] + [(r * math.cos(math.pi / 2 * i / rings), h * math.sin(math.pi / 2 * i / rings))
                             for i in range(1, rings + 1)]
        prof[-1] = (0.0, h)
        self.lathe(role, prof, seg=seg, xf=xf)

    def ball(self, role, r, xf=I4, seg=8, rings=4, sz=1.0):
        prof = [(0.0, -r * sz)]
        for i in range(1, rings):
            a = -math.pi / 2 + math.pi * i / rings
            prof.append((r * math.cos(a), r * sz * math.sin(a)))
        prof.append((0.0, r * sz))
        self.lathe(role, prof, seg=seg, xf=xf)

    def torus(self, role, R, r, xf=I4, major=32, minor=6, plane="xy", arc=360.0, start=0.0, edge_role=None):
        path, closed = circle_path(R, major, plane, start, arc)
        up = {"xy": (0, 0, 1), "xz": (0, 1, 0), "yz": (1, 0, 0)}[plane]
        self.sweep(role, path, circ_profile(r, minor), up=up, closed_path=closed, caps=True, xf=xf,
                   edge_role=edge_role)

    def ring_flat(self, role, r_out, r_in, z0, h, seg=32, rot=0.0, xf=I4, bev=0.01, edge_role=None, bseg=1):
        """Washer with real thickness (flat ring, axis Z)."""
        lr, e = self._roles(role, edge_role)
        t = bmesh.new()
        rr = math.radians(rot)

        def circ(r, z):
            return [t.verts.new((r * math.cos(rr + 2 * math.pi * i / seg), r * math.sin(rr + 2 * math.pi * i / seg), z))
                    for i in range(seg)]

        ob_, ot_, ib_, it_ = circ(r_out, z0), circ(r_out, z0 + h), circ(r_in, z0), circ(r_in, z0 + h)
        for i in range(seg):
            j = (i + 1) % seg
            t.faces.new((ob_[i], ob_[j], ot_[j], ot_[i]))
            t.faces.new((it_[j], it_[i], ib_[i], ib_[j]))
            t.faces.new((ot_[i], ot_[j], it_[j], it_[i]))
            t.faces.new((ib_[j], ib_[i], ob_[i], ob_[j]))
        self._commit(t, lr, xf, bev, bseg, 30.0, True, e)

    # ---------------------------------------------------------------- output
    def build(self, name=None, origin=(0, 0, 0), uv="box", smooth=True, parent=None, smooth_angle=38.0):
        name = name or self.name
        me = bpy.data.meshes.new(name)
        me.from_pydata(self.V, [], self.F)
        for r in self.slots:
            me.materials.append(bmat.get(r))
        me.polygons.foreach_set("material_index", self.MI)
        me.update()
        ob = bpy.data.objects.new(name, me)
        bpy.context.collection.objects.link(ob)
        bpy.context.view_layer.update()
        if uv == "box":
            bs_uv.box_uv_metres(ob)
        if smooth:
            M.smooth(ob, smooth_angle)
        if tuple(origin) != (0, 0, 0):
            o = Vector(origin)
            for v in me.vertices:
                v.co -= o
            ob.location = o
        if parent is not None:
            ob.parent = parent
        return ob


# ---------------------------------------------------------------------------------------- ornament library
def cloud_poly(lobes, n=48, cx=None, cy=None):
    """Outline (CCW) of the union of circles [(cx, cy, r), ...], by radial raycast from a centre point.
    Star-shaped relative to the centre, which holds for a ruyi cloud head."""
    if cx is None:
        cx = sum(l[0] for l in lobes) / len(lobes)
    if cy is None:
        cy = sum(l[1] for l in lobes) / len(lobes)
    pts = []
    for i in range(n):
        a = 2 * math.pi * i / n
        dx, dy = math.cos(a), math.sin(a)
        best = 0.0
        for (lx, ly, r) in lobes:
            ox, oy = lx - cx, ly - cy
            b = ox * dx + oy * dy
            c = ox * ox + oy * oy - r * r
            disc = b * b - c
            if disc < 0:
                continue
            tt = b + math.sqrt(disc)
            best = max(best, tt)
        pts.append((cx + dx * best, cy + dy * best))
    return pts


def ruyi_poly(w):
    """Ruyi cloud head, width w, local (Y,Z): three scalloped lobes on top + a rounded tail pointing down."""
    lobes = [(0.0, 0.17 * w, 0.15 * w), (-0.21 * w, 0.03 * w, 0.13 * w), (0.21 * w, 0.03 * w, 0.13 * w),
             (0.0, -0.17 * w, 0.10 * w)]
    return cloud_poly(lobes, 56, 0.0, 0.02 * w)


def scroll_pts(R, turns=1.15, n=12, ccw=True, a0=0.0, shrink=0.78):
    """Inward spiral in a 2D plane; returns [(y,z)] starting at radius R."""
    out = []
    for i in range(n + 1):
        t = i / n
        a = math.radians(a0) + (1 if ccw else -1) * 2 * math.pi * turns * t
        r = R * (1.0 - shrink * t)
        out.append((r * math.cos(a), r * math.sin(a)))
    return out


def s_scroll_path(R, n=10, turns=1.05):
    """Cloud-scroll: two opposed spirals meeting at the origin (S shape), returned as local (y,z) points."""
    A = scroll_pts(R, turns, n, ccw=True, a0=0.0)       # starts at (R,0) relative to centre cA
    B = scroll_pts(R, turns, n, ccw=True, a0=180.0)
    a_pts = [(p[0] - R, p[1]) for p in A]               # centre at (-R,0): starts at origin going up
    b_pts = [(p[0] + R, p[1]) for p in B]               # centre at (+R,0): starts at origin going down
    return list(reversed(a_pts)) + b_pts[1:]


def s_scroll(B, xf, R, role="BS_Gold", w=0.014, t=0.010, n=9, turns=1.05, rot=0.0):
    pts = s_scroll_path(R, n, turns)
    ang = math.radians(rot)
    c, s = math.cos(ang), math.sin(ang)
    path = [Vector((0.0, p[0] * c - p[1] * s, p[0] * s + p[1] * c)) for p in pts]
    B.sweep(role, path, rect_profile(t, w), up=(1, 0, 0), xf=xf, caps=True)


def spiral_scroll(B, xf, R, role="BS_Gold", w=0.014, t=0.010, n=14, turns=1.3, ccw=True, a0=0.0):
    pts = scroll_pts(R, turns, n, ccw, a0)
    path = [Vector((0.0, p[0], p[1])) for p in pts]
    B.sweep(role, path, rect_profile(t, w), up=(1, 0, 0), xf=xf, caps=True)


def studs(B, xf, pts_yz, r=0.016, role="BS_Gold", h=None, seg=6):
    for (y, z) in pts_yz:
        B.dome(role, r, h if h else r * 0.8, xf=xf @ T(0, y, z) @ RY(90), seg=seg, rings=2)


def diamond_plate(B, xf, s, t=0.03, body="BS_Bronze", edge="BS_Gold", stud="BS_Jade", stud_r=None):
    """45-degree rotated plate with gold edge and a jade stud (REF gate corner brackets)."""
    B.box(body, (t, s, s), xf @ RX(45), bev=0.012, edge_role=edge, panels={"+x": (s * 0.14, t * 0.4)})
    sr = stud_r if stud_r else s * 0.17
    B.dome(stud, sr, sr * 0.9, xf=xf @ T(t / 2 + 0.004, 0, 0) @ RY(90), seg=8, rings=3)


def plaque(B, xf, w, h, t=0.026, body="BS_Bronze", edge="BS_Gold", inlay="BS_Gold", rivets=True, motif="lozenge"):
    """Bronze plaque with recessed dark field (floor at local x=0), gold edge, corner rivets and an inlay motif."""
    B.box(body, (t, w, h), xf, bev=0.007, edge_role=edge, panels={"+x": (min(w, h) * 0.14, -t * 0.5)},
          panel_role="BS_DarkMetal", cull=("-x",))
    if rivets:
        o = min(w, h) * 0.075
        studs(B, xf @ T(t / 2, 0, 0), [(-w / 2 + o, -h / 2 + o), (w / 2 - o, -h / 2 + o),
                                       (-w / 2 + o, h / 2 - o), (w / 2 - o, h / 2 - o)], r=min(w, h) * 0.03, role=inlay,
               seg=6)
    m = min(w, h)
    if motif == "lozenge":
        B.box(inlay, (0.010, m * 0.42, m * 0.42), xf @ T(0.003, 0, 0) @ RX(45), bev=0.0)
        B.box("BS_DarkMetal", (0.012, m * 0.22, m * 0.22), xf @ T(0.004, 0, 0) @ RX(45), bev=0.0)
    elif motif == "scroll":
        s_scroll(B, xf @ T(0.003, 0, 0), m * 0.16, role=inlay, w=0.011, t=0.008, n=7)


def lantern(B, xf, s=1.0, roof="BS_Bronze", frame_role="BS_Gold", body="BS_Bronze", glow="BS_LanternGlow", seg=6,
            hang_ring=True, lattice=True, lite=False):
    """Pierced hexagonal lantern, local origin at the bottom tip, +Z up, height ~0.49*s.
    Glow core is smaller than the cage, so posts, rails and diamond lattice read against it."""
    sg = seg
    B.lathe(frame_role, [(0.0, 0.0), (0.012 * s, 0.012 * s), (0.022 * s, 0.045 * s), (0.0, 0.05 * s)], seg=6, xf=xf)
    B.lathe(body, [(0.03 * s, 0.045 * s), (0.092 * s, 0.062 * s), (0.098 * s, 0.092 * s), (0.086 * s, 0.1 * s)],
            seg=sg, xf=xf)
    B.lathe(glow, [(0.0, 0.098 * s), (0.060 * s, 0.1 * s), (0.060 * s, 0.318 * s), (0.0, 0.32 * s)], seg=sg, xf=xf)
    B.lathe("BS_Bronze", [(0.0, 0.10 * s), (0.022 * s, 0.10 * s), (0.016 * s, 0.205 * s), (0.0, 0.30 * s)], seg=6, xf=xf,
            closed=False) if False else None
    ra = 0.088 * s                                    # cage vertex radius
    ap = ra * math.cos(math.pi / sg)                  # cage face apothem
    for k in range(sg):
        a = 360.0 * k / sg
        x, y = polar(ra, a)
        B.box(frame_role, (0.020 * s, 0.020 * s, 0.226 * s), xf @ T(x, y, 0.21 * s) @ RZ(a), bev=0.0)
        if not lattice:
            continue
        # diamond lattice on the face between this post and the next
        fa = a + 180.0 / sg
        fx, fy = polar(ap, fa)
        ff = xf @ T(fx, fy, 0.21 * s) @ RZ(fa)
        h = 0.052 * s
        for sy in (-1, 1):
            for sz in (-1, 1):
                B.box(frame_role, (0.010 * s, h * 1.41, 0.008 * s),
                      ff @ T(0, sy * h * 0.5, sz * h * 0.5) @ RX(-45 * sy * sz), bev=0.0)
        B.box(frame_role, (0.012 * s, 0.032 * s, 0.032 * s), ff @ RX(45), bev=0.0)
    if not lite:
        B.ring_flat(body, 0.1 * s, 0.075 * s, 0.098 * s, 0.014 * s, seg=sg, xf=xf, bev=0.0)
        B.ring_flat(body, 0.1 * s, 0.075 * s, 0.31 * s, 0.03 * s, seg=sg, xf=xf, bev=0.0)
    B.lathe(roof, [(0.0, 0.34 * s), (0.138 * s, 0.342 * s), (0.152 * s, 0.358 * s), (0.118 * s, 0.358 * s),
                   (0.07 * s, 0.39 * s), (0.034 * s, 0.418 * s), (0.0, 0.422 * s)], seg=sg, xf=xf)
    if not lite:
        B.ring_flat(frame_role, 0.156 * s, 0.136 * s, 0.356 * s, 0.008 * s, seg=sg, xf=xf, bev=0.0)
    B.ball(frame_role, 0.02 * s, xf @ T(0, 0, 0.434 * s), seg=6, rings=3)
    B.lathe(frame_role, [(0.012 * s, 0.446 * s), (0.0, 0.47 * s)], seg=4, xf=xf, closed=False)
    if hang_ring:
        B.torus(frame_role, 0.024 * s, 0.005 * s, xf @ T(0, 0, 0.476 * s), major=10, minor=4, plane="xz")


def chain(B, xf, length, role="BS_Gold", link=0.03, w=0.012):
    n = max(1, int(round(length / link)))
    for i in range(n):
        B.box(role, (w, w * 0.8, link * 0.95) if i % 2 == 0 else (w * 0.8, w, link * 0.95),
              xf @ T(0, 0, -(i + 0.5) * link), bev=0.002)


def swan_arm(B, xf, pts, r=0.016, role="BS_Bronze", edge=None, n=14, taper=0.7):
    """Tube along a bezier through 4 control points (local space)."""
    path = bezier(pts[0], pts[1], pts[2], pts[3], n)
    sc = [1.0 - (1.0 - taper) * i / n for i in range(n + 1)]
    B.sweep(role, path, circ_profile(r, 8), up=(0, 1, 0), scales=sc, xf=xf)


# --------------------------------------------------------------------------------------------- output / QC
def tris(ob):
    return M.tri_count(ob)


def save_and_export(root_name, objects, blend_rel, fbx_rel):
    blend = os.path.join(ROOT, blend_rel)
    os.makedirs(os.path.dirname(blend), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=blend)
    bs_export.export_fbx(os.path.join(ROOT, fbx_rel), objects=objects)


def preview_tune(lantern_strength=1.1, jade_strength=1.4):
    """QC-render only (called AFTER save/export): BS_LanternGlow/JadeGlow at the table strength clip to white under
    AgX (the 'flat white lantern' problem). Unity keeps the table value and adds bloom."""
    g = bpy.data.materials.get("BS_Glass")
    if g is not None:
        for attr, val in (("surface_render_method", "BLENDED"), ("blend_method", "BLEND")):
            try:
                setattr(g, attr, val)
            except Exception:
                pass
        try:
            g.use_backface_culling = False
            g.show_transparent_back = False
        except Exception:
            pass
    # QC only: swap the emissive roles to a pure Emission shader (no diffuse/specular wash) with a tone-mapping-friendly colour.
    for nm, col, st in (("BS_LanternGlow", (1.0, 0.42, 0.06), lantern_strength), ("BS_JadeGlow", (0.05, 0.85, 0.80), jade_strength)):
        m = bpy.data.materials.get(nm)
        if m is None or m.node_tree is None:
            continue
        nt = m.node_tree
        out = nt.nodes.get("Material Output")
        em = nt.nodes.new("ShaderNodeEmission")
        em.inputs["Color"].default_value = (col[0], col[1], col[2], 1.0)
        em.inputs["Strength"].default_value = st
        nt.links.new(em.outputs["Emission"], out.inputs["Surface"])


def _warm_world(strength=float(os.environ.get("BS_SKY", "0.55")), sun_elev_deg=38.0, sun_rot_deg=-35.0):
    """QC-only replacement for bs_render._world: same physical sky, multiplied by a warm tint so gold/bronze reflect a
    warm horizon (the stock sky is blue and turns gold mint-green). bs_render.py itself is untouched."""
    w = bpy.data.worlds.new("BS_QC_World") if "BS_QC_World" not in bpy.data.worlds else bpy.data.worlds["BS_QC_World"]
    w.use_nodes = True
    nt = w.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputWorld")
    bg = nt.nodes.new("ShaderNodeBackground")
    sky = nt.nodes.new("ShaderNodeTexSky")
    sky.sky_type = "MULTIPLE_SCATTERING"
    sky.sun_disc = False
    sky.sun_elevation = math.radians(sun_elev_deg)
    sky.sun_rotation = math.radians(sun_rot_deg)
    sky.altitude = 3000.0
    sky.air_density = 1.0
    mix = nt.nodes.new("ShaderNodeMix")           # sky x warm tint
    mix.data_type = "RGBA"
    mix.blend_type = "MULTIPLY"
    mix.inputs[0].default_value = 1.0
    mix.inputs[7].default_value = (1.0, 0.88, 0.72, 1.0)
    nt.links.new(sky.outputs["Color"], mix.inputs[6])
    mix2 = nt.nodes.new("ShaderNodeMix")          # 55% toward a warm cream so gold/bronze reflect warmth
    mix2.data_type = "RGBA"
    mix2.inputs[0].default_value = 0.45
    nt.links.new(mix.outputs[2], mix2.inputs[6])
    mix2.inputs[7].default_value = (1.0, 0.84, 0.62, 1.0)
    nt.links.new(mix2.outputs[2], bg.inputs["Color"])
    bg.inputs["Strength"].default_value = strength
    nt.links.new(bg.outputs["Background"], out.inputs["Surface"])
    bpy.context.scene.world = w


def _warm_sun(energy=float(os.environ.get("BS_SUN", "2.8")), elev_deg=38.0, rot_deg=-35.0):
    if "BS_QC_Sun" in bpy.data.objects:
        return
    d = bpy.data.lights.new("BS_QC_Sun", "SUN")
    d.energy = energy
    d.color = (1.0, 0.92, 0.80)
    d.angle = math.radians(1.5)
    o = bpy.data.objects.new("BS_QC_Sun", d)
    bpy.context.collection.objects.link(o)
    o.rotation_euler = (math.radians(90.0 - elev_deg), 0, math.radians(rot_deg))
    # soft warm fill from the opposite side so the shaded faces keep stone colour
    f = bpy.data.lights.new("BS_QC_Fill", "SUN")
    f.energy = 0.55
    f.color = (1.0, 0.86, 0.7)
    fo = bpy.data.objects.new("BS_QC_Fill", f)
    bpy.context.collection.objects.link(fo)
    fo.rotation_euler = (math.radians(60.0), 0, math.radians(rot_deg + 150.0))


bs_render._world = _warm_world      # monkeypatch in THIS process only
bs_render._sun = _warm_sun


def qc_scene(proxy_pos=(2.0, -2.0), ground_r=14.0):
    """Ground plane + human proxy placement for QC renders."""
    if "BS_QC_Ground" not in bpy.data.objects:
        mt = bpy.data.materials.new("BS_QC_GroundMat")
        mt.use_nodes = True
        b = mt.node_tree.nodes.get("Principled BSDF")
        b.inputs["Base Color"].default_value = (0.50, 0.44, 0.37, 1)
        b.inputs["Roughness"].default_value = 0.9
        bpy.ops.mesh.primitive_plane_add(size=ground_r * 2, location=(0, 0, -0.004))
        g = bpy.context.active_object
        g.name = "BS_QC_Ground"
        g.data.materials.append(mt)
    bs_render._proxy()
    for nm, dz in (("BS_QC_Human", 0.725), ("BS_QC_Head", 1.66)):
        o = bpy.data.objects[nm]
        o.location = (proxy_pos[0], proxy_pos[1], dz)


def qc_render(out_dir, name, tag, focus, size, views=("hero34", "front", "top"), extra=None, proxy_pos=(2.0, -2.0)):
    """Render the standard views (bs_render.render_views, 1.8 m proxy) + optional close-ups; keep every iteration."""
    import shutil
    qc_scene(proxy_pos)
    try:
        bpy.context.scene.view_settings.look = "AgX - Punchy"
    except Exception:
        try:
            bpy.context.scene.view_settings.look = "Punchy"
        except Exception:
            pass
    paths = bs_render.render_views(out_dir, name, focus=focus, size=size, views=views, proxy=True)
    sc = bpy.context.scene
    for item in (extra or []):
        label, loc, target, fov = item[:4]
        hide = list(item[4]) if len(item) > 4 else []
        hide += ["BS_QC_Human", "BS_QC_Head"]          # close-ups never show the proxy
        for hn in hide:
            if hn in bpy.data.objects:
                bpy.data.objects[hn].hide_render = True
        sc.camera = bs_render._cam("BS_QC_Cam_" + label, loc, target, fov)
        p = os.path.join(out_dir, "%s_%s.jpg" % (name, label))
        sc.render.filepath = p
        bpy.ops.render.render(write_still=True)
        for hn in hide:
            if hn in bpy.data.objects:
                bpy.data.objects[hn].hide_render = False
        paths.append(p)
        print("[RENDER]", p)
    it = os.path.join(out_dir, "iter")
    os.makedirs(it, exist_ok=True)
    for p in paths:
        b = os.path.basename(p)
        shutil.copy(p, os.path.join(it, b.replace(".jpg", "_%s.jpg" % tag)))
    return paths


def empty(name, loc=(0, 0, 0), parent=None, kind="PLAIN_AXES", size=0.2):
    e = bpy.data.objects.new(name, None)
    e.empty_display_type = kind
    e.empty_display_size = size
    bpy.context.collection.objects.link(e)
    e.location = loc
    if parent is not None:
        e.parent = parent
    return e


def fpanel(B, xf, w, h, t=0.03, body="BS_Bronze", field="BS_DarkMetal", line="BS_Gold", motif=None, rim=0.05):
    """Framed panel: bronze frame, recessed dark field (floor at local x ~ 0), gold edge, optional gold motif."""
    B.box(body, (t, w, h), xf, bev=0.007, edge_role=line, panels={"+x": (rim, -t * 0.55)}, panel_role=field, cull=("-x",))
    xm = t * 0.5 - t * 0.55
    m = min(w, h)
    if motif == "ruyi":
        s_scroll(B, xf @ T(xm, 0, 0), m * 0.20, role=line, w=0.017, t=0.012, n=9)
        for sy in (-1, 1):
            spiral_scroll(B, xf @ T(xm, sy * w * 0.34, 0), m * 0.07, role=line, w=0.012, t=0.010, n=8, turns=1.1,
                          ccw=(sy > 0))
    elif motif == "scroll":
        s_scroll(B, xf @ T(xm, 0, 0), m * 0.18, role=line, w=0.016, t=0.012, n=8)
    elif motif == "dscroll":
        for sy in (-1, 1):
            s_scroll(B, xf @ T(xm, sy * w * 0.24, 0), min(w * 0.2, h * 0.34), role=line, w=0.016, t=0.012, n=8)
    elif motif == "lozenge":
        B.box(line, (0.010, m * 0.40, m * 0.40), xf @ T(xm + 0.002, 0, 0) @ RX(45), bev=0.0)
        B.box(field, (0.012, m * 0.22, m * 0.22), xf @ T(xm + 0.003, 0, 0) @ RX(45), bev=0.0)
    elif motif == "jade":
        B.dome("BS_Jade", m * 0.20, m * 0.16, xf @ T(xm, 0, 0) @ RY(90), seg=8, rings=3)
        B.torus(line, m * 0.25, m * 0.03, xf @ T(xm + 0.004, 0, 0) @ RY(90), major=14, minor=4, plane="xy")


def octa_prism(B, apo, z0, z1, role, bev=0.02, edge=None, rot=22.5, bseg=1):
    R = apo / math.cos(math.radians(22.5))
    poly = [(R * math.cos(math.radians(rot + 45 * k)), R * math.sin(math.radians(rot + 45 * k))) for k in range(8)]
    B.prism(role, poly, z0, z1, bev=bev, edge_role=edge, bseg=bseg)


def helix_path(r, z0, z1, turns, a0=0.0, n=40):
    return [Vector((r * math.cos(math.radians(a0) + 2 * math.pi * turns * i / n),
                    r * math.sin(math.radians(a0) + 2 * math.pi * turns * i / n),
                    z0 + (z1 - z0) * i / n)) for i in range(n + 1)]


def band_ring(builder, role, R, width_axis, thick, xf, plane="xz", major=40, arc=360.0, start=0.0, edge_role=None):
    """Flat hoop band (armillary ring): `width_axis` along the ring's axis, `thick` radial."""
    path, closed = circle_path(R, major, plane, start, arc)
    up = {"xy": (0, 0, 1), "xz": (0, 1, 0), "yz": (1, 0, 0)}[plane]
    builder.sweep(role, path, rect_profile(width_axis, thick), up=up, closed_path=closed, caps=True, xf=xf,
                  edge_role=edge_role)


def octa_footing(B, scale=1.0, plaque_front=True):
    """Stepped octagonal stone footing (3 tiers, panelled) + gold line. Returns top z (0.33*scale)."""
    s = scale
    octa_prism(B, 0.30 * s, 0.0, 0.11 * s, "BS_StoneBase", 0.012 * s, "BS_StoneTrim")
    octa_prism(B, 0.24 * s, 0.11 * s, 0.24 * s, "BS_Stone", 0.010 * s, "BS_StoneTrim")
    octa_prism(B, 0.185 * s, 0.24 * s, 0.33 * s, "BS_StoneTrim", 0.010 * s, "BS_Stone")
    for (k, a, fr) in octagon_frames(0.24 * s, 0.175 * s, 0.0):
        B.box("BS_StoneTrim", (0.02, 0.17 * s, 0.075 * s), fr, bev=0.0, panels={"+x": (0.016, -0.006)},
              panel_role="BS_Stone", cull=("-x",))
    for (k, a, fr) in octagon_frames(0.30 * s, 0.055 * s, 0.0):
        if k % 2 == 0:
            B.box("BS_StoneTrim", (0.016, 0.20 * s, 0.05 * s), fr, bev=0.0, panels={"+x": (0.012, -0.005)},
                  panel_role="BS_Stone", cull=("-x",))
    if plaque_front:
        plaque(B, frame(0, -0.24 * s, 0.175 * s, 270.0), 0.20 * s, 0.085 * s, t=0.02, motif="lozenge")
    R = 0.185 * s / math.cos(math.radians(22.5))
    B.ring_flat("BS_Gold", R - 0.012, R - 0.03, 0.33 * s - 0.003, 0.008, seg=8, rot=22.5, bev=0.0)
    return 0.33 * s
