"""PRP_RiftGate - lane rift node gate. Modelled from REF03 + ref_crops/gate_left.jpg, gate_right.jpg.

Front = Blender -Y. Pivot at ground centre of the threshold. Centre opening is EMPTY except the child
meshes PortalDisc (flat, faces -Y, planar UV 0..1) and GroundRing (flat annulus, polar UV).
Run: blender -b --factory-startup --python Tools/blender/model_prp_riftgate.py   (BS_ROOT = repo root)
"""
import math
import os
import sys

sys.path.insert(0, os.path.join(os.environ["BS_ROOT"], "Tools", "blender"))
import bpy
import bmesh
from mathutils import Vector
import props_lib as P
from props_lib import T, RX, RY, RZ, I4, Builder

ROOT = P.ROOT
ITER = os.environ.get("BS_ITER", "v1")
bpy.ops.wm.read_factory_settings(use_empty=True)
P.bs_export.setup_scene_units()

B = Builder("Gate")

# ---------------------------------------------------------------------------- layout numbers (metres)
PL_H1, PL_H2 = 0.17, 0.35           # threshold plinth tiers (top = 0.35)
Z0 = 0.35
X_IN, X_OUT = 1.30, 1.76            # pillar shaft inner/outer faces
PIL_W = X_OUT - X_IN                # 0.46
PIL_D = 0.50
XC = (X_IN + X_OUT) / 2             # 1.53
Z_CAP = 2.86                        # shaft top
Z_LIN = 3.16                        # underside of lintel
DISC_Z, DISC_R = 1.93, 1.25
FRONT, BACK = -90.0, 90.0           # wall yaw
YF = PIL_D / 2                      # |y| of pillar front face
SHAFT = "BS_StoneTrim"              # cream veined limestone read; BS_Stone for floors/footings


def octa(apo, z0, z1, role, bev, edge=None):
    R = apo / math.cos(math.radians(22.5))
    poly = [(R * math.cos(math.radians(22.5 + 45 * k)), R * math.sin(math.radians(22.5 + 45 * k))) for k in range(8)]
    B.prism(role, poly, z0, z1, bev=bev, edge_role=edge, bseg=1)


def framed_panel(xf, w, h, t=0.03, body="BS_Bronze", field="BS_Wood", line="BS_Gold", motif=None, rim=0.05, rel=0.0):
    """Bronze frame with a recessed dark field, gold edge lines and an optional gold motif."""
    B.box(body, (t, w, h), xf, bev=0.007, edge_role=line, panels={"+x": (rim, -t * 0.55)}, panel_role=field,
          cull=("-x",))
    xm = t * 0.5 - t * 0.55 + 0.0
    if motif == "ruyi":      # cloud-head: one big S-scroll + two small curls (reads as yunwen, not as a club symbol)
        P.s_scroll(B, xf @ T(xm, 0, 0), min(w, h) * 0.20, role=line, w=0.017, t=0.012, n=9)
        for sy in (-1, 1):
            P.spiral_scroll(B, xf @ T(xm, sy * w * 0.34, 0), min(w, h) * 0.07, role=line, w=0.012, t=0.010, n=8,
                            turns=1.1, ccw=(sy > 0))
    elif motif == "scroll":
        P.s_scroll(B, xf @ T(xm, 0, 0), min(w, h) * 0.18, role=line, w=0.016, t=0.012, n=8)
    elif motif == "dscroll":     # double s-scroll for long panels
        for sy in (-1, 1):
            P.s_scroll(B, xf @ T(xm, sy * w * 0.24, 0), min(w * 0.2, h * 0.34), role=line, w=0.016, t=0.012, n=8)


# ================================================================================ THRESHOLD PLINTH
B.tag("plinth")
octa(2.20, 0.0, PL_H1, "BS_StoneBase", 0.022)
octa(2.02, PL_H1, PL_H2, "BS_Stone", 0.02)
for (k, a, fr) in P.octagon_frames(2.20, 0.0, 0.0):                  # tier-1 wall panels
    B.box("BS_StoneTrim", (0.03, 1.40, 0.10), fr @ T(0.0, 0, PL_H1 / 2), bev=0.005, panels={"+x": (0.025, -0.008)},
          cull=("-x",))
for (k, a, fr) in P.octagon_frames(2.02, PL_H1, 0.0):                # tier-2 wall panels
    B.box("BS_StoneTrim", (0.03, 1.20, 0.10), fr @ T(0.0, 0, (PL_H2 - PL_H1) / 2), bev=0.005,
          panels={"+x": (0.025, -0.008)}, cull=("-x",))
for (k, a, fr) in P.octagon_frames(2.02, 0.0, 0.0):
    if k in (0, 2, 4, 6):                                             # bronze plaques on the 4 cardinal flats
        P.plaque(B, fr @ T(0.0, 0, PL_H1 + 0.085), 0.30, 0.12, motif="lozenge")
B.ring_flat("BS_Gold", 1.99, 1.97, PL_H2 - 0.004, 0.01, seg=8, rot=22.5, bev=0.0)  # gold inlay line, inside the edge
for k in range(8):                                                    # seam inlays (marble keys) on the top
    a = 22.5 + 45 * k
    x, y = P.polar(1.90, a)
    B.box("BS_StoneTrim", (0.20, 0.035, 0.012), P.frame(x, y, PL_H2, a), bev=0.0, cull=("-z",))

# ================================================================================ PILLARS
for sx in (-1, 1):
    B.tag("pillar")
    xc = sx * XC
    out_face = "+x" if sx > 0 else "-x"
    # footing: weathered blocky stone with recessed side panels + marble cornice step
    B.box("BS_StoneBase", (PIL_W + 0.12, PIL_D + 0.10, 0.52), T(xc, 0, Z0 + 0.26), bev=0.016,
          panels={"-y": (0.07, -0.012), "+y": (0.07, -0.012), out_face: (0.07, -0.012)}, panel_role="BS_Stone",
          cull=("-z",))
    B.box("BS_StoneTrim", (PIL_W + 0.20, PIL_D + 0.16, 0.07), T(xc, 0, Z0 + 0.555), bev=0.018, cull=("-z",))
    # shaft in 4 courses (real seams); front/back faces have recessed panels
    zs = [0.99, 1.46, 1.93, 2.40, Z_CAP]
    for i in range(4):
        B.box(SHAFT, (PIL_W, PIL_D, zs[i + 1] - zs[i] - 0.004), T(xc, 0, (zs[i] + zs[i + 1]) / 2), bev=0.013,
              edge_role="BS_StoneBase", panels={"-y": (0.06, -0.012), "+y": (0.06, -0.012)},
              cull=("-z", "+z"))
    for zz in (1.30, 2.62):                                         # carved lozenge inlays on the shaft faces
        for (yaw, yy) in ((FRONT, -1), (BACK, 1)):
            fr = P.frame(xc, yy * PIL_D / 2, zz, yaw)
            B.box("BS_Gold", (0.012, 0.12, 0.12), fr @ T(-0.005, 0, 0) @ RX(45), bev=0.0)
            B.box("BS_Wood", (0.014, 0.07, 0.07), fr @ T(-0.004, 0, 0) @ RX(45), bev=0.0)
    # bronze corner straps on the footing + bronze front/back plaques
    for (cx, cy) in ((xc - 0.25, -0.25), (xc + 0.25, -0.25), (xc - 0.25, 0.25), (xc + 0.25, 0.25)):
        B.box("BS_Bronze", (0.045, 0.045, 0.46), T(cx, cy, Z0 + 0.26), bev=0.006, edge_role="BS_Gold", cull=("-z",))
    for (yaw, yy) in ((FRONT, -1), (BACK, 1)):
        fr = P.frame(xc, yy * (PIL_D + 0.10) / 2, Z0 + 0.26, yaw)
        P.plaque(B, fr @ T(0.0, 0, 0.0), 0.26, 0.22, motif="scroll" if yy < 0 else "lozenge")
    B.box("BS_Gold", (PIL_W + 0.03, PIL_D + 0.03, 0.03), T(xc, 0, 1.005), bev=0.007, cull=("-z",))
    B.box("BS_Gold", (PIL_W + 0.03, PIL_D + 0.03, 0.03), T(xc, 0, Z_CAP - 0.045), bev=0.007, cull=("-z",))
    # ---- bronze bracket band (REF: wide bronze cross-bracket on each pillar) with side arms
    B.tag("bracket")
    zb = 1.96
    B.box("BS_Bronze", (PIL_W + 0.09, PIL_D + 0.09, 0.28), T(xc, 0, zb), bev=0.011, edge_role="BS_Gold",
          panels={"-y": (0.055, -0.012), "+y": (0.055, -0.012)}, panel_role="BS_Wood", cull=("-z", "+z"))
    B.box("BS_Gold", (PIL_W + 0.12, PIL_D + 0.12, 0.026), T(xc, 0, zb + 0.152), bev=0.005, cull=("-z",))
    B.box("BS_Gold", (PIL_W + 0.12, PIL_D + 0.12, 0.026), T(xc, 0, zb - 0.152), bev=0.005, cull=("+z",))
    for sgn in (-1, 1):
        xa = xc + sgn * (PIL_W / 2 + 0.045 + 0.09)
        B.box("BS_Bronze", (0.18, 0.17, 0.10), T(xa, 0, zb), bev=0.009, edge_role="BS_Gold", cull=("-x", "+x") if False else ())
        B.box("BS_Gold", (0.04, 0.19, 0.12), T(xa + sgn * 0.10, 0, zb), bev=0.006)
    for (yaw, yy) in ((FRONT, -1), (BACK, 1)):
        fr = P.frame(xc, yy * (PIL_D + 0.09) / 2, zb, yaw)
        P.diamond_plate(B, fr @ T(0.0, 0, 0.0), 0.17, t=0.028) if yy < 0 else P.plaque(B, fr, 0.20, 0.17, motif=None)
    # ---- lamps (front): standing lantern on the band; amber candle sconce below it (REF: small flames on brackets)
    yfb = -(PIL_D + 0.09) / 2
    B.lathe("BS_Gold", [(0.0, 0.0), (0.07, 0.0), (0.078, 0.01), (0.05, 0.028), (0.02, 0.045), (0.016, 0.075)], seg=8,
            xf=P.frame(xc, yfb, zb + 0.14, 0))
    P.lantern(B, P.frame(xc, yfb, zb + 0.212, 0), s=0.74, hang_ring=False)
    for dz, rs in ((-0.30, 1.0), (-0.52, 0.8)):
        B.box("BS_Bronze", (0.07, 0.07, 0.03), P.frame(xc, yfb - 0.035, zb + dz, 0), bev=0.005, edge_role="BS_Gold")
        B.lathe("BS_Gold", [(0.0, 0.0), (0.03 * rs, 0.0), (0.04 * rs, 0.02), (0.02 * rs, 0.04), (0.014 * rs, 0.06)],
                seg=8, xf=P.frame(xc, yfb - 0.04, zb + dz + 0.015, 0))
        B.lathe("BS_LanternGlow", [(0.0, 0.0), (0.014 * rs, 0.012), (0.017 * rs, 0.06), (0.008 * rs, 0.11), (0.0, 0.13)],
                seg=6, xf=P.frame(xc, yfb - 0.04, zb + dz + 0.07, 0))
    # back: warm candle lamp only
    B.lathe("BS_LanternGlow", [(0.0, 0.0), (0.022, 0.01), (0.026, 0.07), (0.012, 0.14), (0.0, 0.17)], seg=6,
            xf=P.frame(xc, (PIL_D + 0.09) / 2, zb + 0.18, 0))
    # ---- capital: bronze neck + cap that projects toward the opening, with studs
    B.tag("cap")
    B.box("BS_Bronze", (PIL_W + 0.05, PIL_D + 0.05, 0.06), T(xc, 0, Z_CAP + 0.03), bev=0.009, edge_role="BS_Gold",
          cull=("-z",))
    xcap = xc - sx * 0.03
    B.box("BS_Bronze", (PIL_W + 0.14, PIL_D + 0.14, 0.24), T(xcap, 0, Z_CAP + 0.06 + 0.12), bev=0.012, edge_role="BS_Gold",
          cull=("-z",))
    for (yaw, yy) in ((FRONT, -1), (BACK, 1)):
        fr = P.frame(xcap, yy * (PIL_D + 0.14) / 2, Z_CAP + 0.18, yaw)
        framed_panel(fr @ T(0.0, 0, 0), PIL_W + 0.02, 0.17, t=0.022, rim=0.032,
                     motif="scroll" if yy < 0 else None)
        for sy in (-1, 1):
            B.dome("BS_Gold", 0.014, 0.011, fr @ T(0.0, sy * (PIL_W + 0.02) * 0.43, 0) @ RY(90), seg=6)

# ================================================================================ BASE RAIL between pillars
B.tag("baserail")
XB = X_IN - 0.02
B.box("BS_Bronze", (2 * XB, 0.40, 0.25), T(0, 0, Z0 + 0.125), bev=0.011, edge_role="BS_Gold",
      panels={"-y": (0.05, -0.014), "+y": (0.05, -0.014)}, panel_role="BS_Wood", cull=("-z",))
B.box("BS_Bronze", (2 * XB + 0.04, 0.48, 0.045), T(0, 0, Z0 + 0.25 + 0.0225), bev=0.009, edge_role="BS_Gold",
      cull=("-z",))
B.box("BS_Gold", (2 * XB + 0.06, 0.50, 0.014), T(0, 0, Z0 + 0.295 + 0.007), bev=0.003, cull=("-z",))
for (yaw, yy) in ((FRONT, -1), (BACK, 1)):
    fr = P.frame(0, yy * 0.20, Z0 + 0.125, yaw)
    for dy in (-0.78, 0.78):
        framed_panel(fr @ T(0.0, dy, 0), 0.84, 0.17, t=0.028, motif="dscroll" if yy < 0 else None)
    P.diamond_plate(B, fr @ T(0.014, 0, 0.0), 0.24, t=0.03) if yy < 0 else None
for sx in (-1, 1):                                                    # end blocks that carry the jade diamond brackets
    xe = sx * (XB - 0.11)
    B.box("BS_Bronze", (0.20, 0.42, 0.20), T(xe, 0, Z0 + 0.295 + 0.014 + 0.10), bev=0.011, edge_role="BS_Gold",
          panels={"-y": (0.04, -0.01), "+y": (0.04, -0.01)}, panel_role="BS_Wood", cull=("-z",))
    for (yaw, yy) in ((FRONT, -1), (BACK, 1)):
        fr = P.frame(xe - sx * 0.04, yy * 0.21, Z0 + 0.62, yaw)
        P.diamond_plate(B, fr, 0.19, t=0.03)

# ================================================================================ LINTEL
B.tag("lintel")
LW = 1.84                                          # half width (total 3.68)
LD = 0.64
B.box("BS_Gold", (2 * LW - 0.10, LD - 0.04, 0.03), T(0, 0, Z_LIN + 0.015), bev=0.006, cull=("-z",))             # soffit moulding
B.box("BS_Bronze", (2 * LW, LD, 0.11), T(0, 0, Z_LIN + 0.03 + 0.055), bev=0.012, edge_role="BS_Gold", cull=("-z",))
Z_FAC0, Z_FAC1 = Z_LIN + 0.14, Z_LIN + 0.62
B.box("BS_Bronze", (2 * LW, LD - 0.06, Z_FAC1 - Z_FAC0), T(0, 0, (Z_FAC0 + Z_FAC1) / 2), bev=0.012, edge_role="BS_Gold",
      cull=("-z", "+z"))
zf = (Z_FAC0 + Z_FAC1) / 2
panels = [(-1.55, 0.50, "ruyi"), (-0.80, 0.78, "dscroll"), (0.0, 0.50, "ruyi"), (0.80, 0.78, "dscroll"), (1.55, 0.50, "ruyi")]
for (yaw, yy) in ((FRONT, -1), (BACK, 1)):
    fr = P.frame(0, yy * (LD - 0.06) / 2, zf, yaw)
    sgn = 1 if yaw == FRONT else -1
    for (xp, wp, mot) in panels:
        framed_panel(fr @ T(0.0, xp * sgn, 0), wp, 0.36, t=0.04, motif=mot if yy < 0 else None, rim=0.045)
    for xs in (-1.19, -0.40, 0.40, 1.19):                           # jade studs with gold collars between the panels
        B.dome("BS_Jade", 0.032, 0.026, fr @ T(0.0, xs * sgn, 0) @ RY(90), seg=8, rings=3)
        B.torus("BS_Gold", 0.040, 0.006, fr @ T(0.004, xs * sgn, 0) @ RY(90), major=12, minor=4, plane="xy")
    P.diamond_plate(B, fr @ T(0.04, 0, 0), 0.18, t=0.03)
# upper cornice stack: gold strip, dentil row (front only), overhanging slab, crest
Z_UP = Z_FAC1
B.box("BS_Gold", (2 * LW - 0.04, LD, 0.03), T(0, 0, Z_UP + 0.015), bev=0.005, cull=("-z",))
n = 23
for i in range(n):
    xd = -LW + 0.12 + i * (2 * LW - 0.24) / (n - 1)
    B.box("BS_Bronze", (0.075, 0.06, 0.055), T(xd, -(LD / 2 + 0.02), Z_UP + 0.03 + 0.0275), bev=0.0, cull=("+y", "-z"))
B.box("BS_Bronze", (2 * LW + 0.06, LD + 0.18, 0.09), T(0, 0, Z_UP + 0.085 + 0.045), bev=0.014, edge_role="BS_Gold",
      cull=("-z",))
Z_CRN = Z_UP + 0.175
B.box("BS_Bronze", (2 * LW - 0.10, LD + 0.02, 0.04), T(0, 0, Z_CRN + 0.02), bev=0.008, edge_role="BS_Gold", cull=("-z",),
      panels={"+z": (0.08, 0.018)})                                   # raised bronze plateau with gold edge
B.box("BS_Bronze", (1.20, 0.22, 0.06), T(0, 0, Z_CRN + 0.04 + 0.03 + 0.012), bev=0.009, edge_role="BS_Gold", cull=("-z",))
fr = P.frame(0, -0.111, Z_CRN + 0.10, FRONT)
for yl in (-0.40, 0.0, 0.40):
    P.s_scroll(B, fr @ T(0.0, yl, 0), 0.024, role="BS_Gold", w=0.012, t=0.01, n=7)
for sx in (-1, 1):
    xe = sx * (LW - 0.16)
    B.box("BS_Bronze", (0.26, 0.30, 0.05), T(xe, 0, Z_CRN + 0.04 + 0.025), bev=0.008, edge_role="BS_Gold", cull=("-z",))
    B.lathe("BS_Gold", [(0.0, 0.0), (0.09, 0.0), (0.10, 0.018), (0.05, 0.036), (0.038, 0.085), (0.0, 0.11)], seg=8,
            xf=T(xe, 0, Z_CRN + 0.09))
    B.dome("BS_Jade", 0.028, 0.03, T(xe, 0, Z_CRN + 0.21), seg=8, rings=3)
# under-lintel: inner corner brackets (jade diamonds) + a small front centre pendant
B.tag("lintel_brackets")
for sx in (-1, 1):
    for (yaw, yy) in ((FRONT, -1), (BACK, 1)):
        fr = P.frame(sx * (X_IN - 0.02), yy * 0.20, Z_LIN, yaw)
        sgn = 1 if yaw == FRONT else -1
        P.diamond_plate(B, fr @ T(0.02, -sx * sgn * 0.06, -0.15), 0.21, t=0.03)
    B.box("BS_Bronze", (0.14, 0.40, 0.045), T(sx * (X_IN - 0.01 - 0.03), 0, Z_LIN - 0.0225), bev=0.007, edge_role="BS_Gold")
for (yaw, yy) in ((FRONT, -1), (BACK, 1)):
    fr = P.frame(0, yy * 0.20, Z_LIN, yaw)
    P.diamond_plate(B, fr @ T(0.02, 0, -0.14), 0.19, t=0.03)
    B.box("BS_Bronze", (0.03, 0.12, 0.10), fr @ T(0.015, 0, -0.045), bev=0.005, edge_role="BS_Gold")

B.report()
GATE = B.build("Gate")
print("[RiftGate] tris gate =", P.tris(GATE), " slots =", [m.name for m in GATE.data.materials])

# ================================================================================ PORTAL DISC + GROUND RING (flat, own UV)
def make_disc(name, r, segs, rings, loc, normal_neg_y=True, role="BS_JadeGlow", uv_r=None):
    """Flat disc, normal -Y. Planar UV over `uv_r` (its own radius unless given): the game reads the UV radius as the
    depth of a tunnel, so the disc that closes the throat is mapped over the throat's ring radius, not its own."""
    uv_r = uv_r or r
    bm = bmesh.new()
    uvl = bm.loops.layers.uv.verify()
    c = bm.verts.new((0, 0, 0))
    rows = [[c]]
    for ri in range(1, rings + 1):
        rr = r * ri / rings
        rows.append([bm.verts.new((rr * math.cos(2 * math.pi * j / segs), 0, rr * math.sin(2 * math.pi * j / segs))) for j in range(segs)])
    for j in range(segs):
        k = (j + 1) % segs
        bm.faces.new((c, rows[1][j], rows[1][k]))        # CCW seen from -Y => normal -Y
    for ri in range(1, rings):
        for j in range(segs):
            k = (j + 1) % segs
            bm.faces.new((rows[ri][j], rows[ri + 1][j], rows[ri + 1][k], rows[ri][k]))   # CCW seen from -Y
    for f in bm.faces:
        for l in f.loops:
            l[uvl].uv = (0.5 + l.vert.co.x / (2 * uv_r), 0.5 + l.vert.co.z / (2 * uv_r))
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    me.materials.append(P.bmat.get(role))
    ob = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(ob)
    ob.location = loc
    return ob


def make_horn(name, r0, r1, y0, y1, segs, rings, loc, role, uv_r, power=1.3):
    """The throat: a surface of revolution about the mouth's normal (Y), `r0` round at its ring (`y0`, the front)
    and `r1` at its far end (`y1`, the back): nearly a cone, slightly hollowed (radius ~ (1 - t)^power). A bell
    (round at the ring, turning in at the end) was tried first (Q145): there the radius, which the game's shader
    reads as the depth, hardly changed over the first two thirds of the wall, so the wall came out one flat band.
    The faces look inward and towards the front, so the inside is the front side when the mouth is looked into.
    Planar UV over `uv_r`, as the discs': the game reads the radius as a depth."""
    bm = bmesh.new()
    uvl = bm.loops.layers.uv.verify()
    rows = []
    for ri in range(rings + 1):
        t = ri / rings
        rr = r1 + (r0 - r1) * (1.0 - t) ** power
        y = y0 + (y1 - y0) * t
        rows.append([bm.verts.new((rr * math.cos(2 * math.pi * j / segs), y, rr * math.sin(2 * math.pi * j / segs)))
                     for j in range(segs)])
    for ri in range(rings):
        for j in range(segs):
            k = (j + 1) % segs
            bm.faces.new((rows[ri][j], rows[ri][k], rows[ri + 1][k], rows[ri + 1][j]))    # normal: inwards, to -Y
    for f in bm.faces:
        f.smooth = True
        for l in f.loops:
            l[uvl].uv = (0.5 + l.vert.co.x / (2 * uv_r), 0.5 + l.vert.co.z / (2 * uv_r))
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    me.materials.append(P.bmat.get(role))
    ob = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(ob)
    ob.location = loc
    return ob


def make_annulus(name, r_out, r_in, segs, loc, role):
    """Flat ring in the portal plane (normal -Y), planar UVs: the energy edge round the mouth."""
    bm = bmesh.new()
    uvl = bm.loops.layers.uv.verify()
    rows = [[bm.verts.new((rr * math.cos(2 * math.pi * j / segs), 0, rr * math.sin(2 * math.pi * j / segs))) for j in range(segs)]
            for rr in (r_in, r_out)]
    for j in range(segs):
        k = (j + 1) % segs
        bm.faces.new((rows[0][j], rows[1][j], rows[1][k], rows[0][k]))     # CCW seen from -Y, as the disc rings
    for f in bm.faces:
        for l in f.loops:
            l[uvl].uv = (0.5 + l.vert.co.x / (2 * r_out), 0.5 + l.vert.co.z / (2 * r_out))
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    me.materials.append(P.bmat.get(role))
    ob = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(ob)
    ob.location = loc
    return ob


def make_ring(name, r_out, r_in, segs, loc):
    bm = bmesh.new()
    uvl = bm.loops.layers.uv.verify()
    o = [bm.verts.new((r_out * math.cos(2 * math.pi * j / segs), r_out * math.sin(2 * math.pi * j / segs), 0)) for j in range(segs)]
    i_ = [bm.verts.new((r_in * math.cos(2 * math.pi * j / segs), r_in * math.sin(2 * math.pi * j / segs), 0)) for j in range(segs)]
    for j in range(segs):
        k = (j + 1) % segs
        bm.faces.new((i_[j], o[j], o[k], i_[k]))         # normal +Z
    for f in bm.faces:
        for l in f.loops:
            v = l.vert.co
            ang = math.atan2(v.y, v.x) / (2 * math.pi) % 1.0
            rad = (math.hypot(v.x, v.y) - r_in) / (r_out - r_in)
            l[uvl].uv = (ang, rad)
    # fix seam: loops of the last quad that wrapped to 0 must read 1.0
    for f in bm.faces:
        us = [l[uvl].uv[0] for l in f.loops]
        if max(us) - min(us) > 0.5:
            for l in f.loops:
                if l[uvl].uv[0] < 0.5:
                    l[uvl].uv = (l[uvl].uv[0] + 1.0, l[uvl].uv[1])
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    me.materials.append(P.bmat.get("BS_JadeGlow"))
    ob = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(ob)
    ob.location = loc
    return ob


# The mouth, back to front (the front is -Y): a dark disc, two swirl layers, the energy edge. Until 2026-11-25 it
# was one flat glowing disc. The swirls are separate objects so the game can turn them against each other and
# light them by gate state (Runtime/Boot/RiftGateView.cs).
# The layers are set apart along the normal (Y). Until 2026-11-28 the offsets were written on Z, the height, so the
# three discs lay in one plane and fought for the depth buffer: in the game, and in these previews, the mouth came
# out as jagged shards that changed with every turn of the discs (Docs/VERIFICATION_LOG.md 9.42). The swirl
# pictures themselves are smooth spirals (Art/Textures/Rift/swirl_a.png, swirl_b.png).
DISC = make_disc("PortalDisc", DISC_R, 64, 6, (0, 0.045, DISC_Z), role="BS_RiftBack")
SWIRL_A = make_disc("SwirlA", DISC_R * 0.985, 64, 6, (0, 0.015, DISC_Z), role="BS_RiftSwirl")
SWIRL_B = make_disc("SwirlB", DISC_R * 0.80, 48, 4, (0, -0.015, DISC_Z), role="BS_RiftSwirl2")

# The throat (2026-11-28, afternoon). Until this round the mouth was flat: the discs above, with the depth of a tunnel
# painted by the game's shader (BS_RiftPortal.shader). From the side, which is how the battle camera sees the four
# side gates (43 to 55 degrees off their normal), a flat disc stays a plate. The throat is a horn that is really
# there: 1.23 m round at its ring, 0.16 m in front of the gate's middle plane (0.09 m behind the pillar fronts),
# narrowing to 0.85 m at its far end 0.66 m further back (0.50 m behind the middle plane: it stands 0.25 m out of the
# back of the pillars; no game camera sees the back of a gate), closed by a disc there (Deep, mapped over the ring's
# radius so that the shader's depth carries straight on from the horn's wall). Seen from the side, the far inner wall
# fills the near side of the opening and the far end appears pushed to the far side, as the far end of a real tube
# does; the game darkens the outside of the wall (the faces seen from behind). The energy edge stands at the ring.
# Q145 had a bell 0.52 m deep (end 0.36 m behind the middle plane); it was made deeper and straighter for Q146.
# The flat discs stay in the file: the game hides them (Runtime/Boot/RiftGateView.cs) and -bsRiftFlat shows them again.
R_UV = DISC_R * 0.985                       # the mouth's UV is normalised to this radius
TH_Y0, TH_Y1, TH_R1 = -0.16, 0.50, 0.85     # ring / far end along the normal; radius at the far end
THROAT = make_horn("Throat", R_UV, TH_R1, TH_Y0, TH_Y1, 64, 10, (0, 0, DISC_Z), "BS_RiftSwirl", R_UV)
DEEP = make_disc("Deep", TH_R1 + 0.01, 48, 6, (0, TH_Y1 + 0.01, DISC_Z), role="BS_RiftSwirl2", uv_r=R_UV)
EDGE = make_annulus("PortalEdge", DISC_R, DISC_R * 0.905, 96, (0, TH_Y0 - 0.012, DISC_Z), "BS_JadeGlow")
RING = make_ring("GroundRing", 1.9, 1.55, 96, (0, 0, PL_H2 + 0.006))
root = bpy.data.objects.new("PRP_RiftGate", None)
bpy.context.collection.objects.link(root)
anchor = P.empty("EntryAnchor", (0, 0, 1.4), parent=None, kind="ARROWS", size=0.3)
PARTS = (GATE, DISC, SWIRL_A, SWIRL_B, THROAT, DEEP, EDGE, RING, anchor)
for o in PARTS:
    o.parent = root
DISC.data.calc_loop_triangles()
print("[RiftGate] disc normal y (must be <0):", round(sum(p.normal.y for p in DISC.data.polygons) / len(DISC.data.polygons), 3),
      "uv range", min(l.uv[0] for l in DISC.data.uv_layers[0].data), max(l.uv[0] for l in DISC.data.uv_layers[0].data))
print("[RiftGate] disc tris", P.tris(DISC), "ring tris", P.tris(RING))
print("[RiftGate] bbox x", min(v.co.x for v in GATE.data.vertices), max(v.co.x for v in GATE.data.vertices),
      "z", max(v.co.z for v in GATE.data.vertices), "y", min(v.co.y for v in GATE.data.vertices),
      max(v.co.y for v in GATE.data.vertices))

for _n, _o in (("back", DISC), ("swirlA", SWIRL_A), ("swirlB", SWIRL_B), ("throat", THROAT), ("deep", DEEP), ("edge", EDGE)):
    print("[RiftGate] %s tris %d mat %s" % (_n, P.tris(_o), _o.data.materials[0].name))
_vs = THROAT.data.vertices
print("[RiftGate] throat r at ring", round(math.hypot(_vs[0].co.x, _vs[0].co.z), 3), "y", round(_vs[0].co.y, 3),
      "| r at far end", round(math.hypot(_vs[-1].co.x, _vs[-1].co.z), 3), "y", round(_vs[-1].co.y, 3),
      "| normal y of first face (must be <0: towards the front)", round(THROAT.data.polygons[0].normal.y, 3))
P.save_and_export("PRP_RiftGate", [root] + list(PARTS), "ArtSource/Blender/PRP_RiftGate.blend",
                  "UnityProject/Assets/_Game/Resources/Models/Props/PRP_RiftGate.fbx")
P.preview_tune()
for _o in (DISC, SWIRL_A, SWIRL_B):        # QC renders only (the file is saved and exported above): the flat discs
    _o.hide_render = True                  # would stand in front of the throat, as the game hides them
out = os.path.join(ROOT, "Evidence", "art", "PRP_RiftGate")
P.qc_render(out, "PRP_RiftGate", ITER, focus=(0, 0, 2.25), size=5.5, proxy_pos=(2.7, -2.9),
            extra=[("closeL", (-0.6, -3.4, 3.0), (-1.4, 0, 2.5), 36), ("closeR", (3.6, -3.0, 3.6), (1.2, 0, 3.0), 36),
                   ("throat", (4.4, -3.4, 3.6), (0.5, 0.1, 2.1), 40)])
