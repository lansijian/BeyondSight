"""PRP_Banner - banner pole with crossbar + hanging teal cloth. Total height 3.2 m, cloth 0.9 x 2.0 m.

Children: 'Pole' (wood + bronze + gold + jade, UV0 in metres) and 'Cloth' (BS_Cloth only, UV0 = 0..1 over the cloth's
bounding rectangle: u across the width, v up the height; the swallow-tail silhouette is cut out of that rectangle).
The cloth is a thin double shell (front faces -Y, back faces +Y, back UV mirrored so a pattern reads correctly on both
sides) with a gentle S curve; 17 x 36 quads per face, vertex colours are not used.
Front = -Y, pivot at ground centre of the pole. Run: blender -b --factory-startup --python Tools/blender/model_prp_banner.py
"""
import math
import os
import sys

sys.path.insert(0, os.path.join(os.environ["BS_ROOT"], "Tools", "blender"))
import bpy
import bmesh
import numpy as np
from mathutils import Vector
import props_lib as P
from props_lib import T, RX, RY, RZ, I4, Builder, polar, frame

ROOT = P.ROOT
ITER = os.environ.get("BS_ITER", "v1")
bpy.ops.wm.read_factory_settings(use_empty=True)
P.bs_export.setup_scene_units()

H_TOTAL = 3.20
Z_BAR = 2.90                    # crossbar axis height
CLOTH_W, CLOTH_H = 0.90, 2.00
Z_TOP = 2.855                   # cloth top edge (just under the crossbar)
Y_TOP = -0.095                  # cloth top y: hangs on the FRONT of the bar, clear of the pole (pole radius <= 0.085)
BAR_L = 1.16

# ================================================================================ POLE
B = Builder("Pole")
B.tag("footing")
zf = P.octa_footing(B, 0.80, plaque_front=True)                # 0.264 high
B.tag("pedestal")
z0 = zf
B.lathe("BS_Bronze", [(0.135, z0), (0.135, z0 + 0.02), (0.10, z0 + 0.06), (0.088, z0 + 0.18), (0.088, z0 + 0.26),
                      (0.105, z0 + 0.285), (0.105, z0 + 0.30)], seg=8, rot=22.5, edge_role="BS_Gold")
B.ring_flat("BS_Gold", 0.112, 0.082, z0 + 0.27, 0.016, seg=8, rot=22.5, bev=0.0)
for a in (0, 90, 180, 270):                                     # four gold ribs on the pedestal
    x, y = polar(0.092, a)
    B.box("BS_Gold", (0.012, 0.02, 0.13), frame(x, y, z0 + 0.145, a), bev=0.0)
zp0 = z0 + 0.30
B.tag("pole")
# tapered dark-timber pole with bronze bands and a gold chased collar
B.lathe("BS_Wood", [(0.060, zp0), (0.054, zp0 + 1.0), (0.047, 3.0)], seg=8, rot=22.5, bev=0.0)
for zc, r in ((zp0 + 0.04, 0.078), (1.15, 0.064), (1.75, 0.060), (2.35, 0.057), (2.76, 0.058)):
    B.lathe("BS_Bronze", [(r - 0.03, zc - 0.035), (r, zc - 0.022), (r, zc + 0.022), (r - 0.03, zc + 0.035)], seg=8, rot=22.5,
            edge_role="BS_Gold")
for zc in (1.15, 2.35):                                         # gold inlay lines either side of the mid bands
    for dz in (-0.05, 0.05):
        B.ring_flat("BS_Gold", 0.058, 0.046, zc + dz, 0.008, seg=8, rot=22.5, bev=0.0)
# crossbar: dark timber with bronze sleeves and end caps
B.tag("crossbar")
B.box("BS_Wood", (BAR_L, 0.055, 0.055), T(0, 0, Z_BAR), bev=0.008)
for sx in (-1, 1):
    xe = sx * BAR_L / 2
    B.box("BS_Bronze", (0.075, 0.075, 0.075), T(sx * (BAR_L / 2 - 0.035), 0, Z_BAR), bev=0.008, edge_role="BS_Gold")
    B.lathe("BS_Bronze", [(0.0, 0.0), (0.040, 0.0), (0.048, 0.03), (0.038, 0.06), (0.020, 0.09), (0.0, 0.10)], seg=8,
            xf=T(xe, 0, Z_BAR) @ RY(90 * sx) @ T(0, 0, 0.0))
    B.ball("BS_Gold", 0.030, T(xe + sx * 0.115, 0, Z_BAR), seg=8, rings=4)
    B.dome("BS_Jade", 0.016, 0.018, T(xe + sx * 0.15, 0, Z_BAR) @ RY(90 * sx), seg=8, rings=3)
B.box("BS_Bronze", (0.14, 0.09, 0.09), T(0, 0, Z_BAR), bev=0.010, edge_role="BS_Gold")                    # hub block
for sx in (-1, 1):                                              # cloud-scroll braces pole <-> crossbar (back side, cloth hides the front)
    fr = frame(sx * 0.17, 0.045, Z_BAR - 0.085, 90.0)
    P.s_scroll(B, fr, 0.040, role="BS_Gold", w=0.014, t=0.012, n=7, rot=90)
# hanging rings on the crossbar (cloth is threaded through them)
B.tag("rings")
for i in range(7):
    xr = -0.40 + i * 0.80 / 6
    B.torus("BS_Gold", 0.040, 0.007, T(xr, 0, Z_BAR) @ RX(0), major=14, minor=4, plane="yz")
    B.box("BS_Gold", (0.034, 0.105, 0.010), T(xr, Y_TOP / 2 - 0.0, Z_TOP + 0.012), bev=0.0)          # tab: ring -> cloth hem
    B.box("BS_Gold", (0.034, 0.010, 0.050), T(xr, 0.0, Z_BAR - 0.040), bev=0.0)
B.box("BS_Gold", (CLOTH_W + 0.02, 0.026, 0.020), T(0, Y_TOP - 0.004, Z_TOP + 0.006), bev=0.003)   # gold hem rail on the cloth top
# pole top: lotus cup, gold ball, jade drop, spire to 3.20 m
B.tag("finial")
B.lathe("BS_Bronze", [(0.047, 3.0), (0.075, 3.015), (0.085, 3.045), (0.060, 3.075), (0.038, 3.09)], seg=8, rot=22.5,
        edge_role="BS_Gold")
B.ring_flat("BS_Gold", 0.090, 0.068, 3.030, 0.014, seg=8, rot=22.5, bev=0.0)
B.ball("BS_Gold", 0.045, T(0, 0, 3.125), seg=8, rings=4)
B.dome("BS_Jade", 0.024, 0.030, T(0, 0, 3.155), seg=8, rings=3)
B.lathe("BS_Gold", [(0.014, 3.17), (0.007, 3.19), (0.0, 3.20)], seg=6, closed=False)
POLE = B.build("Pole")
B.report()


# ================================================================================ CLOTH
def build_cloth(nx=16, nz=36):
    W, H = CLOTH_W, CLOTH_H
    zmin = Z_TOP - H
    P_ = 0.30                                              # tail depth
    prof = [(0.0, P_), (0.25, 0.0), (0.50, P_ * 0.72), (0.75, 0.0), (1.0, P_)]    # swallow-tail: dz above zmin per u

    def dz(u):
        for (u0, d0), (u1, d1) in zip(prof, prof[1:]):
            if u0 <= u <= u1:
                return d0 + (d1 - d0) * (u - u0) / (u1 - u0)
        return prof[-1][1]

    def pos(i, j):
        u = i / nx
        zb = zmin + dz(u)
        z = Z_TOP - (Z_TOP - zb) * j / nz
        t = (Z_TOP - z) / H                                 # 0 at top, 1 at the tail tips
        x = -W / 2 + W * u
        s_curve = 0.040 * (1.0 - math.sin(2 * math.pi * t * 0.92) * min(1.0, t * 3.0))   # gentle S, always toward the viewer
        belly = 0.012 * math.sin(math.pi * u) * t * t                                     # slight forward belly
        x *= 1.0 - 0.015 * t                                                              # hang narrows a touch
        return Vector((x, Y_TOP - s_curve - belly, z)), u, (z - zmin) / H

    bm = bmesh.new()
    uvl = bm.loops.layers.uv.verify()
    th = 0.0045
    front = [[None] * (nz + 1) for _ in range(nx + 1)]
    back = [[None] * (nz + 1) for _ in range(nx + 1)]
    uvs = {}
    for i in range(nx + 1):
        for j in range(nz + 1):
            p, u, v = pos(i, j)
            front[i][j] = bm.verts.new(p + Vector((0, -th, 0)))
            back[i][j] = bm.verts.new(p + Vector((0, th, 0)))
            uvs[(i, j)] = (u, v)

    def mk(vs, fn):
        f = bm.faces.new(vs)
        for l, k in zip(f.loops, vs):
            l[uvl].uv = fn(k)
        return f

    ix = {}
    for i in range(nx + 1):
        for j in range(nz + 1):
            ix[front[i][j]] = (i, j, 0)
            ix[back[i][j]] = (i, j, 1)
    fuv = lambda k: uvs[ix[k][:2]] if ix[k][2] == 0 else (1.0 - uvs[ix[k][:2]][0], uvs[ix[k][:2]][1])
    for i in range(nx):
        for j in range(nz):
            mk([front[i][j], front[i][j + 1], front[i + 1][j + 1], front[i + 1][j]], fuv)                # faces -Y
            mk([back[i][j], back[i + 1][j], back[i + 1][j + 1], back[i][j + 1]], fuv)                   # faces +Y
    # thin side/top/bottom closure strips
    for i in range(nx):
        mk([front[i][0], front[i + 1][0], back[i + 1][0], back[i][0]], fuv)
        mk([front[i][nz], back[i][nz], back[i + 1][nz], front[i + 1][nz]], fuv)
    for j in range(nz):
        mk([front[0][j], back[0][j], back[0][j + 1], front[0][j + 1]], fuv)
        mk([front[nx][j], front[nx][j + 1], back[nx][j + 1], back[nx][j]], fuv)
    me = bpy.data.meshes.new("Cloth")
    bm.to_mesh(me)
    bm.free()
    me.materials.append(P.bmat.get("BS_Cloth"))
    ob = bpy.data.objects.new("Cloth", me)
    bpy.context.collection.objects.link(ob)
    tips = [pos(0, nz)[0], pos(nx, nz)[0]]
    return ob, tips


CLOTH, TIPS = build_cloth()
for tp in TIPS:      # tassel beads on the swallow-tail tips are part of the pole mesh group? -> separate small object so cloth stays one material
    pass
# smooth shading for the cloth
for pl in CLOTH.data.polygons:
    pl.use_smooth = True

root = bpy.data.objects.new("PRP_Banner", None)
bpy.context.collection.objects.link(root)
POLE.parent = root
CLOTH.parent = root

# ---- numbers
def stats(ob):
    zs = [v.co.z for v in ob.data.vertices]
    xs = [v.co.x for v in ob.data.vertices]
    ys = [v.co.y for v in ob.data.vertices]
    return min(xs), max(xs), min(ys), max(ys), min(zs), max(zs)

pt, ct = P.tris(POLE), P.tris(CLOTH)
sp, sc_ = stats(POLE), stats(CLOTH)
print("[Banner] tris pole=%d cloth=%d total=%d" % (pt, ct, pt + ct))
print("[Banner] pole bbox x[%.2f,%.2f] y[%.2f,%.2f] z[%.2f,%.2f]" % sp)
print("[Banner] cloth bbox x[%.3f,%.3f] y[%.3f,%.3f] z[%.3f,%.3f]  w=%.2f h=%.2f" % (sc_ + (sc_[1] - sc_[0], sc_[5] - sc_[4])))
uvs_ = [l.uv for l in CLOTH.data.uv_layers[0].data]
print("[Banner] cloth UV range u[%.3f,%.3f] v[%.3f,%.3f]" % (min(u[0] for u in uvs_), max(u[0] for u in uvs_), min(u[1] for u in uvs_), max(u[1] for u in uvs_)))
print("[Banner] slots pole=%s cloth=%s" % ([m.name for m in POLE.data.materials], [m.name for m in CLOTH.data.materials]))
nrm = sum(p.normal.y for p in CLOTH.data.polygons if p.index < 36 * 16 * 2) / max(1, 36 * 16 * 2)
print("[Banner] mean |normal.y| of cloth quads (sign alternates front/back by design):", round(nrm, 3))

P.save_and_export("PRP_Banner", [root, POLE, CLOTH], "ArtSource/Blender/PRP_Banner.blend",
                  "UnityProject/Assets/_Game/Resources/Models/Props/PRP_Banner.fbx")
P.preview_tune()

# ---- QC-only: procedural test pattern (gold cloud + frame) so the 0..1 UV layout is visible. Not a shipping texture.
def qc_cloth_texture(path):
    """QC ONLY: shows the 0..1 UV layout (gold cloud heads + border + an 'up' bar). Row 0 of a Blender image is v = 0."""
    Wp, Hp = 512, 1152
    yy, xx = np.mgrid[0:Hp, 0:Wp].astype(np.float32)
    v = yy / Hp
    u = xx / Wp
    img = np.zeros((Hp, Wp, 4), np.float32)
    img[..., :] = (0.07, 0.30, 0.32, 1.0)
    gold = np.array((0.95, 0.72, 0.26, 1.0), np.float32)
    for off, w in ((0.040, 0.006), (0.065, 0.003)):
        img[(np.abs(np.minimum(u, 1 - u) - off) < w)] = gold
    img[(np.abs(v - 0.985) < 0.004) & (u > 0.04) & (u < 0.96)] = gold
    img[(v > 0.945) & (v < 0.972) & (u > 0.12) & (u < 0.88)] = gold          # 'up' bar at the top
    circles = [(0.0, 0.17, 0.15), (-0.21, 0.03, 0.13), (0.21, 0.03, 0.13), (0.0, -0.17, 0.10)]
    for (cx, cy, s) in ((0.5, 0.80, 0.80), (0.5, 0.53, 0.80), (0.5, 0.27, 0.80)):
        px = (u - cx) * 0.9
        py = (v - cy) * 2.0
        d = np.full(u.shape, 9.0, np.float32)
        for (ox, oy, r) in circles:
            d = np.minimum(d, np.sqrt((px - ox * s) ** 2 + (py - oy * s) ** 2) - r * s)
        img[(np.abs(d) < 0.007)] = gold
        img[(np.abs(d + 0.030) < 0.0035)] = gold
    im = bpy.data.images.new("qc_banner_uv", Wp, Hp)
    im.pixels.foreach_set(img.reshape(-1))
    im.filepath_raw = path
    im.file_format = "PNG"
    im.save()
    return im


out = os.path.join(ROOT, "Evidence", "art", "PRP_Banner")
os.makedirs(out, exist_ok=True)
im = qc_cloth_texture(os.path.join(out, "PRP_Banner_uvtest_QC_only.png"))
m = P.bmat.get("BS_Cloth")
nt = m.node_tree
tx = nt.nodes.new("ShaderNodeTexImage")
tx.image = im
bsdf = nt.nodes.get("Principled BSDF")
nt.links.new(tx.outputs["Color"], bsdf.inputs["Base Color"])
m.use_backface_culling = False

P.qc_render(out, "PRP_Banner", ITER, focus=(0, 0, 1.55), size=3.5, proxy_pos=(1.7, -1.2),
            extra=[("closeCloth", (1.7, -3.3, 1.5), (0, 0, 1.4), 30), ("closeTop", (1.2, -1.6, 3.15), (0, 0, 2.85), 34),
                   ("back", (-1.6, 3.3, 1.8), (0, 0, 1.6), 34), ("side", (4.4, 0.0, 1.7), (0, 0, 1.65), 28)])
