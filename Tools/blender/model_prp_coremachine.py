"""PRP_CoreMachine - central jade core on the main altar. Modelled from REF01 + ref_crops/r1_core_platform.jpg, core.jpg.

~5.3 m tall, 3.6 m radius (octagon corner radius 3.57). Front = Blender -Y (the stair flight and the glass window face -Y).
Children: Body (static), CoreGlow (helix + crystals + glow rings, BS_JadeGlow only), Ring_Outer / Ring_Mid / Ring_Inner
(great rings, origin = ring centre on the axis, rotate about Z), Glass (BS_Glass vessel).
Run: blender -b --factory-startup --python Tools/blender/model_prp_coremachine.py   (BS_ROOT = repo root)
"""
import math
import os
import sys

sys.path.insert(0, os.path.join(os.environ["BS_ROOT"], "Tools", "blender"))
import bpy
from mathutils import Vector
import props_lib as P
from props_lib import T, RX, RY, RZ, I4, Builder, polar, frame

ROOT = P.ROOT
ITER = os.environ.get("BS_ITER", "v1")
bpy.ops.wm.read_factory_settings(use_empty=True)
P.bs_export.setup_scene_units()

B = Builder("Body")          # static stone + bronze
B.bev_min = 0.075
G = Builder("CoreGlow")      # emissive jade only
GL = Builder("Glass")        # BS_Glass vessel
RO, RM, RI = Builder("Ring_Outer"), Builder("Ring_Mid"), Builder("Ring_Inner")

# ------------------------------------------------------------------------------------- main heights (m)
T1_A, T1_Z0, T1_Z1 = 3.30, 0.00, 0.30
T2_A, T2_Z0, T2_Z1 = 2.85, 0.30, 0.58
T3_A, T3_Z0, T3_Z1 = 2.40, 0.58, 0.86
Z_DECK = T3_Z1
Z_VES0, Z_VES1 = 0.86, 1.25          # bronze vessel base
Z_GL0, Z_GL1 = 1.25, 2.95            # glass cylinder
Z_CAP0, Z_CAP1 = 2.95, 3.40          # bronze capital ring
Z_AN0, Z_AN1 = 3.40, 3.54            # annulus ring
Z_RC = 3.70                          # armillary ring centre
R_PIL = 1.12                         # pillar radius
PIL_ANG = [0, 60, 120, 180, 240, 300]
FRONT = 270.0

# ============================================================================================ PLINTH
B.tag("plinth")
P.octa_prism(B, T1_A, T1_Z0, T1_Z1, "BS_StoneBase", 0.022, "BS_StoneTrim")
P.octa_prism(B, T2_A, T2_Z0, T2_Z1, "BS_Stone", 0.02, "BS_StoneTrim")
P.octa_prism(B, T3_A, T3_Z0, T3_Z1, "BS_StoneTrim", 0.018, "BS_Stone")
for tier, (apo, z0, z1, wf) in enumerate(((T1_A, T1_Z0, T1_Z1, 0.62), (T2_A, T2_Z0, T2_Z1, 0.62), (T3_A, T3_Z0, T3_Z1, 0.60))):
    side = 2 * apo * math.tan(math.radians(22.5))
    for (k, a, fr) in P.octagon_frames(apo, (z0 + z1) / 2, 0.0):
        # long recessed field panel in the middle of each flat + two small blind squares either side
        B.box("BS_StoneTrim", (0.03, side * wf, (z1 - z0) * 0.62), fr @ T(0.0, 0, 0), bev=0.0,
              panels={"+x": (0.035, -0.012)}, panel_role="BS_Stone", cull=("-x",))
        if tier == 2:
            continue
        for sy in (-1, 1):
            B.box("BS_StoneTrim", (0.03, (z1 - z0) * 0.5, (z1 - z0) * 0.5), fr @ T(0.0, sy * side * 0.40, 0), bev=0.0,
                  panels={"+x": (0.02, -0.008)}, panel_role="BS_Stone", cull=("-x",))
# bronze plaques on the four cardinal flats of T1 and T2, scroll plaques centred on diagonals of T1
for (k, a, fr) in P.octagon_frames(T1_A, 0.15, 0.0):
    if k in (0, 2, 4, 6):
        P.plaque(B, fr @ T(0.0, 0, 0.0), 0.50, 0.17, motif="lozenge")
    else:
        P.plaque(B, fr @ T(0.0, 0, 0.0), 0.32, 0.16, motif="scroll")
for (k, a, fr) in P.octagon_frames(T2_A, 0.44, 0.0):
    if k in (0, 2, 4, 6):
        P.plaque(B, fr @ T(0.0, 0, 0.0), 0.38, 0.14, motif="scroll")
# gold inlays: T3 deck octagon line and a circle line, T2 deck line
B.ring_flat("BS_Gold", T3_A * 0.93 / math.cos(math.radians(22.5)), T3_A * 0.93 / math.cos(math.radians(22.5)) - 0.03,
            Z_DECK - 0.003, 0.010, seg=8, rot=22.5, bev=0.0)
B.ring_flat("BS_Gold", 1.80, 1.77, Z_DECK - 0.003, 0.010, seg=48, bev=0.0)
B.ring_flat("BS_Gold", T2_A * 0.94 / math.cos(math.radians(22.5)), T2_A * 0.94 / math.cos(math.radians(22.5)) - 0.03,
            T2_Z1 - 0.003, 0.010, seg=8, rot=22.5, bev=0.0)
B.ring_flat("BS_Gold", T1_A * 0.95 / math.cos(math.radians(22.5)), T1_A * 0.95 / math.cos(math.radians(22.5)) - 0.03,
            T1_Z1 - 0.003, 0.010, seg=8, rot=22.5, bev=0.0)
# marble keys across the deck seams
for k in range(8):
    a = 22.5 + 45 * k
    for (apo, z, ln) in ((T3_A, Z_DECK, 0.34), (T2_A, T2_Z1, 0.42), (T1_A, T1_Z1, 0.5)):
        R = apo / math.cos(math.radians(22.5)) * 0.90
        x, y = polar(R, a)
        B.box("BS_StoneTrim", (ln, 0.05, 0.012), frame(x, y, z, a), bev=0.0, cull=("-z",))

# ---- front stair flight (-Y) T0 -> T1 -> T2 -> T3
B.tag("stairs")
fr0 = frame(0, 0, 0, FRONT)
for (i, (z_top, a_in, depth)) in enumerate(((0.15, T1_A, 0.46), (0.44, T2_A, 0.44), (0.72, T3_A, 0.42))):
    width = 1.36 - 0.06 * i
    xc = a_in + depth / 2 - 0.02 + (0.0 if i else 0.0)
    xc = a_in + depth / 2 if i else T1_A + depth / 2
    zb = {0: 0.0, 1: T1_Z1, 2: T2_Z1}[i]
    B.box("BS_StoneTrim", (depth, width, z_top - zb), fr0 @ T(xc, 0, (z_top + zb) / 2), bev=0.012,
          edge_role="BS_Stone", cull=("-z",))
    B.box("BS_Gold", (0.025, width - 0.04, 0.012), fr0 @ T(xc + depth / 2 - 0.015, 0, z_top + 0.002), bev=0.0)
# cheek posts + standing lanterns at the head of the first stair flanking the flight
for sy in (-1, 1):
    px = T1_A - 0.30
    py = sy * 0.92
    B.box("BS_Bronze", (0.22, 0.22, 0.20), fr0 @ T(px, py, T1_Z1 + 0.10), bev=0.01, edge_role="BS_Gold", cull=("-z",))
    B.box("BS_Bronze", (0.15, 0.15, 0.66), fr0 @ T(px, py, T1_Z1 + 0.20 + 0.33), bev=0.008, edge_role="BS_Gold",
          panels={"+x": (0.03, -0.01), "-x": (0.03, -0.01), "+y": (0.03, -0.01), "-y": (0.03, -0.01)}, panel_role="BS_DarkMetal",
          cull=("-z", "+z"))
    B.box("BS_Gold", (0.19, 0.19, 0.03), fr0 @ T(px, py, T1_Z1 + 0.88), bev=0.005)
    B.box("BS_Bronze", (0.20, 0.20, 0.07), fr0 @ T(px, py, T1_Z1 + 0.93), bev=0.008, edge_role="BS_Gold")
    P.lantern(B, fr0 @ T(px, py, T1_Z1 + 0.965), s=0.9, hang_ring=False, lattice=False, lite=True)

# ============================================================================================ RAIL RING (on T3)
B.tag("rail")
RR = 2.20                                           # post circumradius
RA = RR * math.cos(math.radians(22.5))              # flat apothem
RSIDE = 2 * RR * math.sin(math.radians(22.5))
ZP = Z_DECK
for k in range(8):                                  # posts at plinth corners
    a = 22.5 + 45 * k
    x, y = polar(RR, a)
    fp = frame(x, y, ZP, a)
    B.box("BS_Bronze", (0.26, 0.26, 0.16), fp @ T(0, 0, 0.08), bev=0.01, edge_role="BS_Gold", cull=("-z",))     # plinth block
    B.box("BS_Bronze", (0.17, 0.17, 0.60), fp @ T(0, 0, 0.16 + 0.30), bev=0.008, edge_role="BS_Gold",
          panels={"+x": (0.04, -0.01)}, panel_role="BS_DarkMetal", cull=("-z", "+z"))
    B.box("BS_Gold", (0.21, 0.21, 0.03), fp @ T(0, 0, 0.78), bev=0.004)
    B.box("BS_Bronze", (0.23, 0.23, 0.07), fp @ T(0, 0, 0.83), bev=0.008, edge_role="BS_Gold")
    if abs(((a - FRONT + 180) % 360) - 180) > 30:         # lantern on 6 posts (not the two beside the entry)
        P.lantern(B, fp @ T(0, 0, 0.865), s=0.86, hang_ring=False, lattice=False, lite=True)
    else:                                                 # entry posts: tall finial + jade bead
        B.lathe("BS_Gold", [(0.0, 0.0), (0.075, 0.0), (0.08, 0.02), (0.045, 0.06), (0.03, 0.2), (0.05, 0.24),
                            (0.02, 0.30), (0.0, 0.34)], seg=8, xf=fp @ T(0, 0, 0.865))
        B.dome("BS_Jade", 0.035, 0.035, fp @ T(0, 0, 1.22), seg=8, rings=3)
for (k, a, fr) in P.octagon_frames(RA, ZP, 0.0):         # rail flats centred on 0,45,...,315
    if abs(((a - FRONT + 180) % 360) - 180) < 5:
        # entry: low gold-capped cheek strips on each side of the opening only
        continue
    w = RSIDE - 0.26
    B.box("BS_Bronze", (0.13, w, 0.23), fr @ T(0, 0, 0.115), bev=0.008, edge_role="BS_Gold", cull=("-z",))            # kerb to deck
    P.fpanel(B, fr @ T(0.0, 0, 0.16 + 0.07 + 0.14), w - 0.04, 0.26, t=0.09, motif="jade" if k % 2 == 0 else "lozenge",
             rim=0.05)
    B.box("BS_Bronze", (0.15, w, 0.05), fr @ T(0, 0, 0.16 + 0.07 + 0.28 + 0.025), bev=0.008, edge_role="BS_Gold")    # top rail
    B.box("BS_Gold", (0.17, w - 0.02, 0.016), fr @ T(0, 0, 0.16 + 0.07 + 0.28 + 0.058), bev=0.003)

# ============================================================================================ VESSEL BASE
B.tag("vessel")
VA = 1.52                                           # 12-gon apothem
VR = VA / math.cos(math.radians(15))


def poly_n(n, R, rot):
    return [(R * math.cos(math.radians(rot + 360.0 * i / n)), R * math.sin(math.radians(rot + 360.0 * i / n))) for i in range(n)]


B.prism("BS_Bronze", poly_n(12, VR + 0.10, 15), Z_VES0, Z_VES0 + 0.07, bev=0.01, edge_role="BS_Gold")
B.prism("BS_Bronze", poly_n(12, VR, 15), Z_VES0 + 0.07, Z_VES1 - 0.04, bev=0.01, edge_role="BS_Gold")
B.prism("BS_Gold", poly_n(12, VR + 0.04, 15), Z_VES1 - 0.04, Z_VES1 - 0.015, bev=0.004)
B.ring_flat("BS_Bronze", 1.40, 1.00, Z_VES1 - 0.015, 0.03, seg=24, bev=0.006, edge_role="BS_Gold")       # collar around the glass
for (k, a, fr) in P.octagon_frames(VA, (Z_VES0 + Z_VES1) / 2 + 0.02, 0.0, n=12):
    P.fpanel(B, fr @ T(0.0, 0, 0), 0.50, 0.17, t=0.04, motif="lozenge" if k % 2 else None, rim=0.035)
# base plate inside the glass
B.lathe("BS_Bronze", [(1.02, Z_VES1 - 0.015), (1.02, Z_VES1 + 0.02), (0.94, Z_VES1 + 0.05), (0.0, Z_VES1 + 0.05)], seg=24, rot=0)
B.ring_flat("BS_Gold", 0.95, 0.90, Z_VES1 + 0.045, 0.012, seg=24, bev=0.0)

# ============================================================================================ SIX BRONZE PILLARS
B.tag("pillars")
for a in PIL_ANG:
    x, y = polar(R_PIL, a)
    fp = frame(x, y, Z_GL0, a)
    B.box("BS_Bronze", (0.40, 0.42, 0.22), fp @ T(0, 0, 0.11), bev=0.012, edge_role="BS_Gold",
          panels={"+x": (0.05, -0.012)}, cull=("-z",))
    B.box("BS_Gold", (0.38, 0.40, 0.025), fp @ T(0, 0, 0.234), bev=0.004)
    sh0, sh1 = 0.25, 1.44
    B.box("BS_Bronze", (0.28, 0.30, sh1 - sh0), fp @ T(0, 0, (sh0 + sh1) / 2), bev=0.012, edge_role="BS_Gold",
          panels={"+y": (0.05, -0.014), "-y": (0.05, -0.014)}, cull=("-z", "+z"))
    for sy in (-1, 1):                                    # gold rib lines in the side recesses
        B.box("BS_Gold", (0.008, 0.012, sh1 - sh0 - 0.18), fp @ T(0, sy * 0.1475, (sh0 + sh1) / 2), bev=0.0)
    for zc in (sh0 + 0.12, sh1 - 0.12):
        B.box("BS_Gold", (0.31, 0.33, 0.035), fp @ T(0, 0, zc), bev=0.005)
    # outward face: tall framed panel with a jade slit, and a mid medallion
    P.fpanel(B, fp @ T(0.14, 0, 0.72), 0.19, 0.74, t=0.03, rim=0.04)
    B.box("BS_Jade", (0.012, 0.04, 0.50), fp @ T(0.145, 0, 0.72), bev=0.0)
    P.fpanel(B, fp @ T(0.14, 0, 1.17), 0.19, 0.14, t=0.03, motif="lozenge", rim=0.03)
    # capital: flared bronze cap with scroll brackets facing out
    B.box("BS_Bronze", (0.40, 0.42, 0.20), fp @ T(0, 0, 1.44 + 0.10), bev=0.012, edge_role="BS_Gold",
          panels={"+x": (0.05, -0.012)}, cull=("-z",))
    B.box("BS_Gold", (0.44, 0.46, 0.03), fp @ T(0, 0, 1.64 + 0.015), bev=0.004)
    B.box("BS_Bronze", (0.38, 0.40, 0.06), fp @ T(0, 0, 1.64 + 0.03 + 0.03), bev=0.008, edge_role="BS_Gold", cull=("-z",))
    P.s_scroll(B, fp @ T(0.215, 0, 1.54), 0.05, role="BS_Gold", w=0.014, t=0.010, n=8)

# ============================================================================================ GLASS + HELIX (CoreGlow)
GL.tag("glass")
GL.lathe("BS_Glass", [(1.0, Z_GL0 + 0.05), (1.0, Z_GL1)], seg=32, closed=False)
B.tag("glassbands")
B.ring_flat("BS_Gold", 1.045, 0.99, 1.38, 0.04, seg=24, bev=0.0)
B.ring_flat("BS_Gold", 1.045, 0.99, 2.78, 0.04, seg=24, bev=0.0)

G.tag("helix")
Z_H0, Z_H1 = 1.72, 2.62                             # 0.9 m double helix
HR = 0.44
HR = 0.34
for ph in (0.0, 180.0):
    path = P.helix_path(HR, Z_H0, Z_H1, 2.25, a0=ph, n=46)
    G.sweep("BS_JadeGlow", path, P.circ_profile(0.052, 6), up=(0, 0, 1), caps=True)
for i in range(11):                                 # rungs (cross links)
    t_ = i / 10.0
    a = math.radians(360.0 * 2.25 * t_)
    z = Z_H0 + (Z_H1 - Z_H0) * t_
    p0 = Vector((HR * math.cos(a), HR * math.sin(a), z))
    q0 = Vector((p0.x * 0.95, p0.y * 0.95, z))
    q1 = Vector((-p0.x * 0.95, -p0.y * 0.95, z))          # same height: a horizontal rung through the axis
    G.sweep("BS_JadeGlow", [q0, q1], P.circ_profile(0.016, 4), up=(0, 0, 1), caps=True)
for (rr, rm, zz) in ((0.80, 0.030, Z_GL0 + 0.09), (0.60, 0.024, Z_GL0 + 0.15)):   # glowing rings on the floor (REF)
    G.torus("BS_JadeGlow", rr, rm, T(0, 0, zz), major=24, minor=4)
G.lathe("BS_JadeGlow", [(0.0, Z_GL0 + 0.075), (0.52, Z_GL0 + 0.075), (0.55, Z_GL0 + 0.09), (0.0, Z_GL0 + 0.095)], seg=32)  # pool
G.lathe("BS_JadeGlow", [(0.30, Z_GL0 + 0.09), (0.12, Z_GL0 + 0.34), (0.07, Z_GL0 + 0.46)], seg=12, closed=False)       # spindle
G.ball("BS_JadeGlow", 0.09, T(0, 0, Z_H0 - 0.08), seg=6, rings=3, sz=1.2)
G.ball("BS_JadeGlow", 0.09, T(0, 0, Z_H1 + 0.08), seg=6, rings=3, sz=1.2)

# ---- glowing band under the capital (REF: teal slits under the ring)
G.tag("capital_glow")
G.ring_flat("BS_JadeGlow", 0.98, 0.92, Z_GL1 - 0.002, 0.012, seg=32, bev=0.0)

# ============================================================================================ CAPITAL RING + ANNULUS
B.tag("capital")
B.ring_flat("BS_Bronze", 1.34, 0.90, Z_CAP0, Z_CAP1 - Z_CAP0, seg=12, rot=15, bev=0.012, edge_role="BS_Gold")
B.ring_flat("BS_Gold", 1.37, 1.28, Z_CAP0 + 0.04, 0.03, seg=12, rot=15, bev=0.004)
B.ring_flat("BS_Gold", 1.37, 1.28, Z_CAP1 - 0.08, 0.03, seg=12, rot=15, bev=0.004)
for (k, a, fr) in P.octagon_frames(1.34 * math.cos(math.radians(15)), (Z_CAP0 + Z_CAP1) / 2 + 0.005, 0.0, n=12):
    P.fpanel(B, fr @ T(0.0, 0, 0.0), 0.44, 0.17, t=0.04, motif="scroll" if k % 2 else None, rim=0.035)
B.lathe("BS_Bronze", [(0.96, Z_CAP0), (0.96, Z_CAP0 + 0.05), (0.0, Z_CAP0 + 0.05)], seg=24)                    # well floor
B.ring_flat("BS_Gold", 0.96, 0.90, Z_CAP0 + 0.05, 0.02, seg=24, bev=0.004)
B.ring_flat("BS_Gold", 0.52, 0.0 + 0.47, Z_CAP0 + 0.05, 0.015, seg=24, bev=0.0)
G.lathe("BS_JadeGlow", [(0.0, Z_CAP0 + 0.065), (0.46, Z_CAP0 + 0.065), (0.40, Z_CAP0 + 0.10), (0.0, Z_CAP0 + 0.115)], seg=24)

# ---- annulus ring: bronze outer rim, gold inner rim, teal glass between (REF: wide flat ring)
B.tag("annulus")
B.ring_flat("BS_Bronze", 2.02, 1.88, Z_AN0, Z_AN1 - Z_AN0 + 0.01, seg=36, bev=0.012, edge_role="BS_Gold")
B.ring_flat("BS_Gold", 1.42, 1.34, Z_AN0, Z_AN1 - Z_AN0 + 0.012, seg=36, bev=0.0)
B.ring_flat("BS_Jade", 1.88, 1.42, Z_AN0 + 0.02, 0.04, seg=36, bev=0.0)
B.ring_flat("BS_Glass", 1.88, 1.42, Z_AN0 + 0.062, 0.016, seg=36, bev=0.0)
for i in range(12):                                  # radial gold seams + jade studs on the outer rim top
    a = 360.0 * i / 12 + 15
    x, y = polar(1.65, a)
    B.box("BS_Gold", (0.46, 0.028, 0.02), frame(x, y, Z_AN0 + 0.085, a), bev=0.003)
    if i % 2:
        continue
    xs, ys = polar(1.95, a + 15)
    B.dome("BS_Jade", 0.03, 0.025, T(xs, ys, Z_AN1 + 0.008), seg=8, rings=2)
    B.ring_flat("BS_Gold", 0.040, 0.030, Z_AN1 + 0.002, 0.008, seg=8, xf=T(xs, ys, 0) , bev=0.0)
for i in range(6):                                   # rim plaques (outer wall)
    a = 360.0 * i / 6
    x, y = polar(2.025, a)
    B.box("BS_Gold", (0.02, 0.22, 0.08), frame(x, y, (Z_AN0 + Z_AN1) / 2 + 0.005, a), bev=0.003, cull=("-x",))
# gusset brackets under the annulus (6 at the pillars + 6 between) with scroll tips
for i in range(12):
    a = 30.0 * i
    fg = frame(0, 0, 0, a) @ RX(90)
    big = (i % 2 == 0)
    xo = 1.88 if big else 1.72
    zlow = Z_AN0 - (0.36 if big else 0.24)
    B.prism("BS_Bronze", [(1.30, zlow), (1.36, zlow), (xo, Z_AN0 - 0.0), (1.30, Z_AN0)], -0.035, 0.035, xf=fg, bev=0.0)
    if big:
        gx, gy = polar(1.50, a)
        for sg in (-1, 1):
            tx, ty = polar(0.037, a + 90.0)
            P.s_scroll(B, frame(gx + sg * tx, gy + sg * ty, Z_AN0 - 0.17, a + 90.0 if sg > 0 else a - 90.0), 0.040,
                       role="BS_Gold", w=0.013, t=0.01, n=5, turns=0.9)
# hanging lanterns under the ring (REF: lanterns at the left/right of the vessel)
for a in (45, 135, 225, 315):
    x, y = polar(1.84, a)
    fa = frame(x, y, Z_AN0, a)
    B.box("BS_Bronze", (0.08, 0.08, 0.05), fa @ T(0, 0, -0.025), bev=0.006, edge_role="BS_Gold")
    B.box("BS_Gold", (0.012, 0.012, 0.40), fa @ T(0, 0, -0.25), bev=0.0)
    P.lantern(B, fa @ T(0, 0, -0.84), s=0.82, hang_ring=False, lattice=False, lite=True)

# ============================================================================================ ARMILLARY DOME
B.tag("armillary")
# axial gold rod from the well to the finial with collars where the rings meet it
B.lathe("BS_Gold", [(0.026, Z_CAP0 + 0.11), (0.026, Z_RC + 1.17)], seg=8, closed=False)
FLOOR = Z_CAP1
RINGS = ((1.15, "Ring_Outer", RO, 0.0), (1.07, "Ring_Mid", RM, 60.0), (1.00, "Ring_Inner", RI, 120.0))
for (R_, nm, builder, tilt) in RINGS:
    builder.tag(nm)
    a_lo = -math.degrees(math.asin((Z_RC - FLOOR) / R_))
    a_hi = 180.0 - a_lo
    xr = T(0, 0, Z_RC) @ RZ(tilt)
    P.band_ring(builder, "BS_Bronze", R_, 0.095, 0.034, xr, "xz", 24, a_hi - a_lo, a_lo)
    P.band_ring(builder, "BS_Gold", R_, 0.036, 0.040, xr, "xz", 24, a_hi - a_lo, a_lo)          # gold stripe
    for i in range(6):                                   # engraved cloud studs along the band
        a = a_lo + (a_hi - a_lo) * (i + 0.5) / 6
        px, pz = R_ * math.cos(math.radians(a)), R_ * math.sin(math.radians(a))
        builder.box("BS_Gold", (0.050, 0.060, 0.050), xr @ T(px, 0, pz) @ RY(-a), bev=0.0)
    for a in (a_lo, a_hi):                               # feet on the well floor
        px, pz = R_ * math.cos(math.radians(a)), R_ * math.sin(math.radians(a))
        builder.box("BS_Bronze", (0.13, 0.13, 0.07), T(0, 0, Z_RC) @ RZ(tilt) @ T(px, 0, pz - 0.0), bev=0.008)
        builder.box("BS_Gold", (0.15, 0.15, 0.02), T(0, 0, Z_RC) @ RZ(tilt) @ T(px, 0, pz + 0.04), bev=0.003)
    builder.lathe("BS_Gold", [(0.05, -0.018), (0.05, 0.018)], seg=8, xf=T(0, 0, Z_RC + R_))
# bronze collars on the axis rod
for (zc) in (Z_RC + 1.00, Z_RC + 1.07, Z_RC + 1.15):
    B.lathe("BS_Gold", [(0.050, zc - 0.022), (0.060, zc - 0.012), (0.060, zc + 0.012), (0.050, zc + 0.022)], seg=8, closed=True)
# finial (REF: bronze/gold stack with jade beads)
ZF = Z_RC + 1.15
B.lathe("BS_Bronze", [(0.0, ZF), (0.075, ZF + 0.01), (0.085, ZF + 0.05), (0.05, ZF + 0.09), (0.03, ZF + 0.12)], seg=8)
B.lathe("BS_Gold", [(0.03, ZF + 0.12), (0.06, ZF + 0.15), (0.06, ZF + 0.18), (0.03, ZF + 0.22), (0.022, ZF + 0.26)], seg=8, closed=False)
B.lathe("BS_Bronze", [(0.022, ZF + 0.26), (0.05, ZF + 0.285), (0.05, ZF + 0.31), (0.0, ZF + 0.345)], seg=8)
G.tag("crystals")
G.ball("BS_JadeGlow", 0.115, T(0, 0, Z_RC), seg=6, rings=3, sz=1.7)                            # floating core crystal
G.ball("BS_JadeGlow", 0.05, T(0, 0, ZF + 0.395), seg=6, rings=3, sz=1.5)                      # finial crystal
G.torus("BS_JadeGlow", 0.20, 0.010, T(0, 0, Z_RC), major=24, minor=4, plane="xy")

# ============================================================================================ BUILD + HIERARCHY
BODY = B.build("Body")
GLOW = G.build("CoreGlow")
GLASS = GL.build("Glass")
R_O = RO.build("Ring_Outer", origin=(0, 0, Z_RC))
R_M = RM.build("Ring_Mid", origin=(0, 0, Z_RC))
R_I = RI.build("Ring_Inner", origin=(0, 0, Z_RC))
for o in (BODY, GLOW, GLASS, R_O, R_M, R_I):
    o.select_set(False)
B.report()
root = bpy.data.objects.new("PRP_CoreMachine", None)
bpy.context.collection.objects.link(root)
parts = [BODY, GLOW, GLASS, R_O, R_M, R_I]
for o in parts:
    mw = o.matrix_world.copy()
    o.parent = root
    o.matrix_parent_inverse = root.matrix_world.inverted()
tot = sum(P.tris(o) for o in parts)
print("[Core] tris:", {o.name: P.tris(o) for o in parts}, "total", tot)
print("[Core] slots:", {o.name: [m.name for m in o.data.materials] for o in parts})
zmax = max((o.matrix_world @ v.co).z for o in parts for v in o.data.vertices)
rmax = max(math.hypot(*(o.matrix_world @ v.co).xy) for o in parts for v in o.data.vertices)
print("[Core] height m", round(zmax, 2), "max radius", round(rmax, 2))

P.save_and_export("PRP_CoreMachine", [root] + parts, "ArtSource/Blender/PRP_CoreMachine.blend",
                  "UnityProject/Assets/_Game/Resources/Models/Props/PRP_CoreMachine.fbx")
P.preview_tune()
out = os.path.join(ROOT, "Evidence", "art", "PRP_CoreMachine")
P.qc_render(out, "PRP_CoreMachine", ITER, focus=(0, 0, 2.5), size=6.3, proxy_pos=(2.4, -4.6),
            extra=[("closeCore", (2.6, -5.4, 3.4), (0, 0, 2.6), 36), ("closeRing", (-2.0, -4.6, 5.6), (0, 0, 3.6), 36),
                   ("closeRail", (3.4, -3.6, 1.9), (1.4, -1.2, 1.0), 40)])
