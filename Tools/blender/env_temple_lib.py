"""env_temple_lib: shared mesh builder (authored in UNITY world metres) + QC renderer for ENV_Temple / ENV_Far.

Everything is authored in Unity coordinates (x right, y up, z forward) and mapped to Blender with
(bx,by,bz) = (-ux,-uz,uy) at vertex-creation time, so objects sit IN WORLD POSITION (origin = world origin).
Closed solids are oriented outward with bmesh.ops.recalc_face_normals, so winding never has to be reasoned about.
Open sheets (ribbons, clouds) are oriented by a hint direction.
UV0 is box-projected in metres (same rule as bs_uv.box_uv_metres) unless a sheet supplies its own UVs.
"""
import math
import os
import sys

ROOT = os.environ["BS_ROOT"]
sys.path.insert(0, os.path.join(ROOT, "Tools", "blender"))
import bpy
import bmesh
from mathutils import Vector
import bs_export
import bs_materials as bm_
import bs_render

EVID = os.path.join(ROOT, "Evidence", "art")
BLEND_DIR = os.path.join(ROOT, "ArtSource", "Blender")
FBX_DIR = os.path.join(ROOT, "UnityProject", "Assets", "_Game", "Resources", "Models", "Env")


def B(p):
    return (-p[0], -p[2], p[1])


def clamp(x, a, b):
    return a if x < a else (b if x > b else x)


def lerp(a, b, t):
    return a + (b - a) * t


def smoothstep(t):
    t = clamp(t, 0.0, 1.0)
    return t * t * (3 - 2 * t)


# ----------------------------------------------------------------------------- noise
def _h(ix, iy, iz, seed):
    h = (ix * 73856093) ^ (iy * 19349663) ^ (iz * 83492791) ^ (seed * 2654435761)
    h &= 0xFFFFFFFF
    h = ((h ^ (h >> 13)) * 1274126177) & 0xFFFFFFFF
    h ^= h >> 16
    return (h & 0xFFFFFF) / float(0xFFFFFF)


def vnoise(x, y, z, seed=0):
    ix, iy, iz = math.floor(x), math.floor(y), math.floor(z)
    fx, fy, fz = smoothstep(x - ix), smoothstep(y - iy), smoothstep(z - iz)
    c = {}
    for dx in (0, 1):
        for dy in (0, 1):
            for dz in (0, 1):
                c[(dx, dy, dz)] = _h(ix + dx, iy + dy, iz + dz, seed)
    def l(a, b, t):
        return a + (b - a) * t
    x00 = l(c[(0, 0, 0)], c[(1, 0, 0)], fx)
    x10 = l(c[(0, 1, 0)], c[(1, 1, 0)], fx)
    x01 = l(c[(0, 0, 1)], c[(1, 0, 1)], fx)
    x11 = l(c[(0, 1, 1)], c[(1, 1, 1)], fx)
    return l(l(x00, x10, fy), l(x01, x11, fy), fz)


def fbm(x, y, z, seed=0, octaves=3):
    a, f, s, n = 1.0, 1.0, 0.0, 0.0
    for o in range(octaves):
        s += a * vnoise(x * f, y * f, z * f, seed + o * 17)
        n += a
        a *= 0.5
        f *= 2.03
    return s / n


# ----------------------------------------------------------------------------- mesh builder
class MB:
    """One output object (several material slots). All points are Unity-space tuples."""

    def __init__(self, name, smooth=False):
        self.name = name
        self.bm = bmesh.new()
        self.roles = []
        self.smooth = smooth
        self.uvl = self.bm.loops.layers.uv.verify()
        self.man = self.bm.faces.layers.int.new("manual")
        self.xf = None
        self.sm = False     # set True around curved parts (columns, rings) for smooth shading

    def ri(self, role):
        if role not in self.roles:
            self.roles.append(role)
        return self.roles.index(role)

    def P(self, p):
        if self.xf:
            p = self.xf(p)
        return B(p)

    def solid(self, pts, faces, roles, smooth_angle=None):
        """pts: Unity points; faces: tuples of indices; roles: a role or per-face list. Orients outward.
        smooth_angle (2026-11-30, degrees): the faces are smooth-shaded, and an edge where two of them meet at more
        than that angle is sharp. For a mass built of rings (Tools/blender/env_far.py): the walls shade round, the
        rims of the shelves stay hard. Without it every face is flat, as before."""
        vs = [self.bm.verts.new(self.P(p)) for p in pts]
        fs = []
        for k, idx in enumerate(faces):
            ids = []
            for i in idx:
                if not ids or ids[-1] != i:
                    ids.append(i)
            if len(ids) > 1 and ids[0] == ids[-1]:
                ids.pop()
            if len(set(ids)) < 3:
                continue
            try:
                f = self.bm.faces.new([vs[i] for i in ids])
            except ValueError:
                continue
            r = roles if isinstance(roles, str) else roles[k]
            f.material_index = self.ri(r)
            f.smooth = True if smooth_angle is not None else self.sm
            fs.append(f)
        if fs:
            bmesh.ops.recalc_face_normals(self.bm, faces=fs)
            if smooth_angle is not None:
                lim = math.radians(smooth_angle)
                for f in fs:
                    for e in f.edges:
                        if len(e.link_faces) == 2:
                            try:
                                if e.calc_face_angle() > lim:
                                    e.smooth = False
                            except ValueError:
                                pass
        return fs

    def sheet(self, grid, role, hint, uv=None, smooth=True):
        """grid[i][j] Unity points. Quads oriented so the normal faces `hint` (Unity direction)."""
        ni, nj = len(grid), len(grid[0])
        vs = [[self.bm.verts.new(self.P(grid[i][j])) for j in range(nj)] for i in range(ni)]
        hv = Vector(B(hint)) - Vector(B((0, 0, 0)))
        out = []
        for i in range(ni - 1):
            for j in range(nj - 1):
                quad = [vs[i][j], vs[i + 1][j], vs[i + 1][j + 1], vs[i][j + 1]]
                try:
                    f = self.bm.faces.new(quad)
                except ValueError:
                    continue
                f.normal_update()
                if f.normal.dot(hv) < 0:
                    f.normal_flip()
                f.material_index = self.ri(role)
                f.smooth = smooth
                if uv:
                    f[self.man] = 1
                    umap = {vs[i][j]: uv[i][j], vs[i + 1][j]: uv[i + 1][j],
                            vs[i + 1][j + 1]: uv[i + 1][j + 1], vs[i][j + 1]: uv[i][j + 1]}
                    for l in f.loops:
                        l[self.uvl].uv = umap[l.vert]
                out.append(f)
        return out

    def finish(self):
        self.bm.normal_update()
        for f in self.bm.faces:
            if f[self.man]:
                continue
            n = f.normal
            ax = max(range(3), key=lambda i: abs(n[i]))
            for l in f.loops:
                p = l.vert.co
                if ax == 2:
                    uv = (p.x, p.y)
                elif ax == 0:
                    uv = (p.y, p.z)
                else:
                    uv = (p.x, p.z)
                l[self.uvl].uv = uv
        if self.smooth:
            for f in self.bm.faces:
                f.smooth = True
        bmesh.ops.triangulate(self.bm, faces=self.bm.faces[:], quad_method="BEAUTY", ngon_method="EAR_CLIP")
        me = bpy.data.meshes.new(self.name)
        self.bm.to_mesh(me)
        self.bm.free()
        for r in self.roles:
            me.materials.append(bm_.get(r))
        ob = bpy.data.objects.new(self.name, me)
        bpy.context.collection.objects.link(ob)
        return ob


def tris(ob):
    me = ob.data
    me.calc_loop_triangles()
    return len(me.loop_triangles)


def empty(name, p, size=0.5, kind="PLAIN_AXES"):
    e = bpy.data.objects.new(name, None)
    e.empty_display_type = kind
    e.empty_display_size = size
    bpy.context.collection.objects.link(e)
    e.location = B(p)
    return e


class place:
    """with place(m, fn): every point is passed through fn (Unity space) first."""

    def __init__(self, m, fn):
        self.m, self.fn = m, fn

    def __enter__(self):
        self.old = self.m.xf
        old = self.old
        fn = self.fn
        self.m.xf = (lambda p: old(fn(p))) if old else fn
        return self.m

    def __exit__(self, *a):
        self.m.xf = self.old


def offset_xf(ox, oy, oz):
    return lambda p: (p[0] + ox, p[1] + oy, p[2] + oz)


def rotz_xf(c, ang_deg):
    """Rotate about the axis through c parallel to Unity z (ring plane = x-y)."""
    a = math.radians(ang_deg)
    ca, sa = math.cos(a), math.sin(a)
    def f(p):
        dx, dy = p[0] - c[0], p[1] - c[1]
        return (c[0] + dx * ca - dy * sa, c[1] + dx * sa + dy * ca, p[2])
    return f


def _yaw(p, c, yaw):
    if not yaw:
        return p
    a = math.radians(yaw)
    ca, sa = math.cos(a), math.sin(a)
    dx, dz = p[0] - c[0], p[2] - c[2]
    return (c[0] + dx * ca + dz * sa, p[1], c[2] - dx * sa + dz * ca)


# ----------------------------------------------------------------------------- primitives
def box(m, c, s, role, yaw=0.0, top=None, bottom=None):
    """Centre c, size s=(sx,sy,sz). role may be a 6-list (x-,x+,y-,y+,z-,z+)."""
    hx, hy, hz = s[0] / 2, s[1] / 2, s[2] / 2
    pts = []
    for sx in (-1, 1):
        for sy in (-1, 1):
            for sz in (-1, 1):
                pts.append(_yaw((c[0] + sx * hx, c[1] + sy * hy, c[2] + sz * hz), c, yaw))
    faces = [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)]
    if isinstance(role, str):
        roles = [role] * 6
        if bottom:
            roles[2] = bottom
        if top:
            roles[3] = top
    else:
        roles = list(role)
    return m.solid(pts, faces, roles)


def box_b(m, cx, y0, cz, sx, sy, sz, role, yaw=0.0, top=None):
    """Box sitting on y0."""
    return box(m, (cx, y0 + sy / 2, cz), (sx, sy, sz), role, yaw, top=top)


def obox(m, c, ax, ay, az, hx, hy, hz, role):
    """Oriented box: centre c, local unit axes ax/ay/az (Unity vectors), half sizes hx/hy/hz."""
    pts = []
    for sx in (-1, 1):
        for sy in (-1, 1):
            for sz in (-1, 1):
                pts.append(tuple(c[k] + sx * hx * ax[k] + sy * hy * ay[k] + sz * hz * az[k] for k in range(3)))
    faces = [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)]
    roles = [role] * 6 if isinstance(role, str) else list(role)
    return m.solid(pts, faces, roles)


def frustum_rect(m, cx, y0, cz, a0, b0, a1, b1, h, role, top=None, yaw=0.0):
    """Rectangular frustum: half sizes (a0,b0) at the bottom, (a1,b1) at the top."""
    c = (cx, y0, cz)
    pts = []
    for (a, b, y) in ((a0, b0, y0), (a1, b1, y0 + h)):
        for sx, sz in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
            pts.append(_yaw((cx + sx * a, y, cz + sz * b), c, yaw))
    faces = [(0, 1, 2, 3), (7, 6, 5, 4), (0, 4, 5, 1), (1, 5, 6, 2), (2, 6, 7, 3), (3, 7, 4, 0)]
    roles = [role] * 6
    if top:
        roles[1] = top
    return m.solid(pts, faces, roles)


def cyl(m, c, r0, r1, h, n, role, yaw=0.0, top=None):
    """Vertical frustum, c = centre of the bottom face."""
    pts = []
    for i in range(n):
        t = 2 * math.pi * i / n + math.radians(yaw)
        pts.append((c[0] + r0 * math.cos(t), c[1], c[2] + r0 * math.sin(t)))
    if r1 > 1e-6:
        for i in range(n):
            t = 2 * math.pi * i / n + math.radians(yaw)
            pts.append((c[0] + r1 * math.cos(t), c[1] + h, c[2] + r1 * math.sin(t)))
    else:
        pts.append((c[0], c[1] + h, c[2]))
    faces = [tuple(range(n))]
    roles = [role]
    for i in range(n):
        j = (i + 1) % n
        if r1 > 1e-6:
            faces.append((i, j, n + j, n + i))
        else:
            faces.append((i, j, n))
        roles.append(role)
    if r1 > 1e-6:
        faces.append(tuple(range(n, 2 * n)))
        roles.append(top or role)
    return m.solid(pts, faces, roles)


def lathe(m, c, prof, n, role, yaw=0.0, roles=None):
    """Closed solid of revolution about the vertical axis through c. prof = [(r, dy), ...] closed loop."""
    pts, rows = [], []
    for (r, dy) in prof:
        if r < 1e-6:
            pts.append((c[0], c[1] + dy, c[2]))
            rows.append([len(pts) - 1] * n)
        else:
            row = []
            for i in range(n):
                t = 2 * math.pi * i / n + math.radians(yaw)
                pts.append((c[0] + r * math.cos(t), c[1] + dy, c[2] + r * math.sin(t)))
                row.append(len(pts) - 1)
            rows.append(row)
    faces, rl = [], []
    P = len(prof)
    for k in range(P):
        a, b = rows[k], rows[(k + 1) % P]
        for i in range(n):
            j = (i + 1) % n
            faces.append((a[i], a[j], b[j], b[i]))
            rl.append(role if roles is None else roles[k])
    return m.solid(pts, faces, rl)


def tube(m, a, b, r0, r1, n, role, cap=True):
    ax, ay, az = a
    d = (b[0] - ax, b[1] - ay, b[2] - az)
    L = math.sqrt(d[0] ** 2 + d[1] ** 2 + d[2] ** 2) or 1e-6
    d = (d[0] / L, d[1] / L, d[2] / L)
    ref = (0, 1, 0) if abs(d[1]) < 0.9 else (1, 0, 0)
    u = (d[1] * ref[2] - d[2] * ref[1], d[2] * ref[0] - d[0] * ref[2], d[0] * ref[1] - d[1] * ref[0])
    ul = math.sqrt(sum(c * c for c in u))
    u = tuple(c / ul for c in u)
    v = (d[1] * u[2] - d[2] * u[1], d[2] * u[0] - d[0] * u[2], d[0] * u[1] - d[1] * u[0])
    pts = []
    for (p, r) in ((a, r0), (b, r1)):
        for i in range(n):
            t = 2 * math.pi * i / n
            ct, st = math.cos(t), math.sin(t)
            pts.append((p[0] + r * (ct * u[0] + st * v[0]), p[1] + r * (ct * u[1] + st * v[1]),
                        p[2] + r * (ct * u[2] + st * v[2])))
    faces = [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)]
    if cap:
        faces += [tuple(range(n)), tuple(range(n, 2 * n))]
    return m.solid(pts, faces, role)


def extrude_poly(m, poly, a0, a1, plane, role, side_roles=None, cap_role=None):
    """poly = [(u,v)...] simple polygon; extruded along w from a0 to a1.
    plane 'xy': (u,v,w)=(x,y,z); 'zy': (u,v,w)=(z,y,x); 'xz': (u,v,w)=(x,z,y)."""
    def mp(u, v, w):
        if plane == "xy":
            return (u, v, w)
        if plane == "zy":
            return (w, v, u)
        return (u, w, v)
    n = len(poly)
    pts = [mp(u, v, a0) for (u, v) in poly] + [mp(u, v, a1) for (u, v) in poly]
    faces = [tuple(range(n)), tuple(range(2 * n - 1, n - 1, -1))]
    roles = [cap_role or role, cap_role or role]
    for i in range(n):
        j = (i + 1) % n
        faces.append((i, j, n + j, n + i))
        roles.append(side_roles[i] if side_roles else role)
    return m.solid(pts, faces, roles)


def arc_sweep(m, C, prof, roles, a0, a1, steps, flip_d=1.0):
    """Sweep the closed (r,d) profile about the z-parallel axis through C (ring plane x-y).
    point = (Cx + r cos t, Cy + r sin t, Cz + d). Full circle if a1-a0 >= 360."""
    full = (a1 - a0) >= 359.999
    nk = steps if full else steps + 1
    P = len(prof)
    pts = []
    for k in range(nk):
        t = math.radians(a0 + (a1 - a0) * k / steps)
        for (r, d) in prof:
            pts.append((C[0] + r * math.cos(t), C[1] + r * math.sin(t), C[2] + d))
    faces, rl = [], []
    last = nk if full else nk - 1
    for k in range(last):
        k2 = (k + 1) % nk
        for i in range(P):
            i2 = (i + 1) % P
            faces.append((k * P + i, k * P + i2, k2 * P + i2, k2 * P + i))
            rl.append(roles[i] if not isinstance(roles, str) else roles)
    if not full:
        faces.append(tuple(range(P)))
        rl.append(roles[0] if not isinstance(roles, str) else roles)
        faces.append(tuple(range((nk - 1) * P, nk * P)))
        rl.append(roles[0] if not isinstance(roles, str) else roles)
    return m.solid(pts, faces, rl)


# ----------------------------------------------------------------------------- hip roof (shared by temple + far islet pavilions)
def hip_roof(m, c, ax, az, rx, rz, H, lift, y_eave, thick, role_top, role_bot, role_edge, step=0.3, curve=1.5, lq=3.5):
    """Curved hip roof centred on c=(x,_,z). Eave rectangle half sizes (ax,az), flat top half sizes (rx,rz).
    y_eave = height of the eave top edge at mid-edge. Returns the top-height function h(x,z) (relative to c)."""
    def h(x, z):
        ux = (ax - abs(x)) / max(ax - rx, 1e-6)
        uz = (az - abs(z)) / max(az - rz, 1e-6)
        u = clamp(min(ux, uz), 0.0, 1.0)
        return y_eave + H * (u ** curve) + lift * ((abs(x) / ax) ** lq) * ((abs(z) / az) ** lq)
    nx = max(4, int(round(2 * ax / step)))
    nz = max(4, int(round(2 * az / step)))
    if nx % 2:
        nx += 1
    if nz % 2:
        nz += 1
    xs = [-ax + 2 * ax * i / nx for i in range(nx + 1)]
    zs = [-az + 2 * az * j / nz for j in range(nz + 1)]
    pts, top, bot = [], {}, {}
    def idx(p):
        pts.append(p)
        return len(pts) - 1
    for i, x in enumerate(xs):
        for j, z in enumerate(zs):
            y = h(x, z)
            top[(i, j)] = idx((c[0] + x, y, c[2] + z))
    for i, x in enumerate(xs):
        for j, z in enumerate(zs):
            y = h(x, z)
            bot[(i, j)] = idx((c[0] + x, y - thick, c[2] + z))
    faces, rl = [], []
    for i in range(nx):
        for j in range(nz):
            faces.append((top[(i, j)], top[(i + 1, j)], top[(i + 1, j + 1)], top[(i, j + 1)])); rl.append(role_top)
            faces.append((bot[(i, j)], bot[(i, j + 1)], bot[(i + 1, j + 1)], bot[(i + 1, j)])); rl.append(role_bot)
    for i in range(nx):
        faces.append((top[(i, 0)], top[(i + 1, 0)], bot[(i + 1, 0)], bot[(i, 0)])); rl.append(role_edge)
        faces.append((top[(i, nz)], top[(i + 1, nz)], bot[(i + 1, nz)], bot[(i, nz)])); rl.append(role_edge)
    for j in range(nz):
        faces.append((top[(0, j)], top[(0, j + 1)], bot[(0, j + 1)], bot[(0, j)])); rl.append(role_edge)
        faces.append((top[(nx, j)], top[(nx, j + 1)], bot[(nx, j + 1)], bot[(nx, j)])); rl.append(role_edge)
    m.solid(pts, faces, rl)
    return h


# ----------------------------------------------------------------------------- QC rendering
GAME_CAM = (0.0, 26.0, -52.0)
GAME_AIM = (0.0, 4.0, 6.0)


def qc_world(sky=0.9, sun=3.4, sun_dir_u=(-0.45, -0.62, 0.64)):
    """Sky + sun. sun_dir_u = direction the light TRAVELS, in Unity coordinates."""
    bs_render._world(strength=sky)
    if "QC_Sun" in bpy.data.objects:
        bpy.data.objects.remove(bpy.data.objects["QC_Sun"])
    d = bpy.data.lights.new("QC_Sun", "SUN")
    d.energy = sun
    d.angle = math.radians(1.5)
    o = bpy.data.objects.new("QC_Sun", d)
    bpy.context.collection.objects.link(o)
    dv = Vector(B(sun_dir_u)) - Vector(B((0, 0, 0)))
    o.rotation_euler = dv.to_track_quat("-Z", "Y").to_euler()


def qc_cam(name, loc_u, tgt_u, fov_v=44.0, ortho=None):
    if name in bpy.data.objects:
        o = bpy.data.objects[name]
    else:
        cd = bpy.data.cameras.new(name)
        o = bpy.data.objects.new(name, cd)
        bpy.context.collection.objects.link(o)
    cd = o.data
    cd.sensor_fit = "VERTICAL"
    if ortho:
        cd.type = "ORTHO"
        cd.ortho_scale = ortho
    else:
        cd.type = "PERSP"
        cd.angle = math.radians(fov_v)
    cd.clip_start = 0.5
    cd.clip_end = 2000.0
    o.location = B(loc_u)
    d = Vector(B(tgt_u)) - Vector(B(loc_u))
    o.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()
    return o


def qc_render(path, cam, engine=None, samples=24, res=(1280, 720)):
    sc = bpy.context.scene
    sc.render.engine = engine or os.environ.get("BS_ENGINE", "BLENDER_EEVEE")
    if sc.render.engine == "CYCLES":
        sc.cycles.samples = samples
        sc.cycles.device = "CPU"
    else:
        try:
            sc.eevee.taa_render_samples = samples
        except Exception:
            pass
    sc.render.resolution_x, sc.render.resolution_y = res
    sc.render.resolution_percentage = 100
    sc.render.image_settings.file_format = "JPEG"
    sc.render.image_settings.quality = 90
    try:
        sc.view_settings.view_transform = "AgX"
    except Exception:
        pass
    sc.camera = cam
    os.makedirs(os.path.dirname(path), exist_ok=True)
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
    print("[RENDER]", path)


def zoom_fov(zoom, fov_v=44.0):
    return math.degrees(2 * math.atan(math.tan(math.radians(fov_v / 2)) / zoom))


def stage_proxy():
    """QC-only stand-in for the TempleStage platform another agent builds (top y = 8, x +-13, z 14..28)."""
    m = MB("QC_StageProxy")
    box(m, (0, 4.0, 21.0), (26, 8.0, 14), "BS_StoneBase", top="BS_Stone")
    return m.finish()
