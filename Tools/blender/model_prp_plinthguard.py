"""PRP_PlinthGuard - empty guard-slot base pad shown when a slot is available.

Octagonal stone pad, circumradius 1.9 m, 0.25 m high, flats facing the axes. A raised outer band (panelled, gold line), a recessed
marble field in the middle with a circular inset gold ring, a small gold lozenge emblem and eight corner studs. Pivot = ground centre.
Run: blender -b --factory-startup --python Tools/blender/model_prp_plinthguard.py   (BS_ROOT = repo root)
"""
import math
import os
import sys

sys.path.insert(0, os.path.join(os.environ["BS_ROOT"], "Tools", "blender"))
import bpy
import props_lib as P
from props_lib import T, RX, RY, RZ, I4, Builder, polar, frame

ROOT = P.ROOT
ITER = os.environ.get("BS_ITER", "v1")
bpy.ops.wm.read_factory_settings(use_empty=True)
P.bs_export.setup_scene_units()

R_OUT = 1.90                     # circumradius of the outer octagon
Z_A, Z_TOP = 0.14, 0.25
APO = lambda r: r * math.cos(math.radians(22.5))

B = Builder("Pad")
B.tag("tiers")
P.octa_prism(B, APO(R_OUT), 0.0, Z_A, "BS_StoneBase", 0.018, "BS_StoneTrim")                  # lower step, weathered block stone
B.ring_flat("BS_Stone", 1.66, 1.34, Z_A, Z_TOP - Z_A, seg=8, rot=22.5, bev=0.014, edge_role="BS_StoneTrim")   # raised band
P.octa_prism(B, APO(1.34), Z_A, Z_TOP - 0.035, "BS_StoneTrim", 0.0)                           # recessed marble field
# gold lines: band top inner/outer and the circular inset ring
B.ring_flat("BS_Gold", 1.56, 1.52, Z_TOP - 0.004, 0.008, seg=8, rot=22.5, bev=0.0)
B.ring_flat("BS_Gold", 1.36, 1.345, Z_TOP - 0.004, 0.008, seg=8, rot=22.5, bev=0.0)
B.ring_flat("BS_Gold", 1.20, 1.10, Z_TOP - 0.040, 0.012, seg=64, bev=0.0)                    # inset gold ring (circle)
B.ring_flat("BS_Gold", 1.04, 1.02, Z_TOP - 0.038, 0.008, seg=48, bev=0.0)                    # inner hairline
B.tag("panels")
for (k, a, fr) in P.octagon_frames(APO(R_OUT), Z_A / 2, 0.0):                                  # inset panels on the lower step
    B.box("BS_StoneTrim", (0.03, 1.15, 0.085), fr, bev=0.0, panels={"+x": (0.028, -0.010)}, panel_role="BS_Stone",
          cull=("-x",))
for (k, a, fr) in P.octagon_frames(APO(1.66), (Z_A + Z_TOP) / 2, 0.0):                         # panels on the raised band
    B.box("BS_StoneTrim", (0.03, 0.98, 0.06), fr, bev=0.0, panels={"+x": (0.022, -0.008)}, panel_role="BS_Stone", cull=("-x",))
for (k, a, fr) in P.octagon_frames(APO(R_OUT), Z_A / 2, 0.0):
    if k % 2 == 0:
        P.plaque(B, fr @ T(0.016, 0, 0.0), 0.30, 0.095, t=0.02, motif="lozenge")               # bronze plaques on the 4 cardinal flats
B.tag("studs")
for k in range(8):                                                                              # corner studs: bronze block + gold cap + jade
    a = 22.5 + 45 * k
    x, y = polar(1.60, a)
    fp = frame(x, y, Z_TOP, a)
    B.box("BS_Bronze", (0.15, 0.15, 0.045), fp @ T(0, 0, 0.0225), bev=0.008, edge_role="BS_Gold", cull=("-z",))
    B.dome("BS_Jade", 0.030, 0.026, fp @ T(0, 0, 0.045), seg=8, rings=3)
    B.ring_flat("BS_Gold", 0.052, 0.036, 0.0, 0.008, seg=8, xf=fp @ T(0, 0, 0.044), bev=0.0)
for k in range(8):                                                                              # radial gold ticks across the recessed field
    a = 45.0 * k
    x, y = polar(1.27, a)
    B.box("BS_Gold", (0.12, 0.016, 0.010), frame(x, y, Z_TOP - 0.030, a), bev=0.0, cull=("-z",))
# emblem: gold lozenge ring + dark centre, four small scrolls
B.box("BS_Gold", (0.40, 0.40, 0.012), T(0, 0, Z_TOP - 0.032) @ P.RZ(45), bev=0.0, cull=("-z",))
B.box("BS_StoneTrim", (0.30, 0.30, 0.014), T(0, 0, Z_TOP - 0.031) @ P.RZ(45), bev=0.0, cull=("-z",))
B.dome("BS_Gold", 0.055, 0.020, T(0, 0, Z_TOP - 0.027), seg=8, rings=2)
for k in range(4):
    a = 90.0 * k
    x, y = polar(0.50, a)
    P.s_scroll(B, frame(x, y, Z_TOP - 0.028, a) @ RY(-90), 0.050, role="BS_Gold", w=0.016, t=0.012, n=7, rot=90)
B.report()
PAD = B.build("Pad")

root = bpy.data.objects.new("PRP_PlinthGuard", None)
bpy.context.collection.objects.link(root)
PAD.parent = root
xs = [v.co.x for v in PAD.data.vertices]
ys = [v.co.y for v in PAD.data.vertices]
zs = [v.co.z for v in PAD.data.vertices]
rr = max(math.hypot(v.co.x, v.co.y) for v in PAD.data.vertices)
print("[PlinthGuard] tris=%d bbox x[%.2f,%.2f] y[%.2f,%.2f] z[%.3f,%.3f] max radius %.3f slots=%s" % (
    P.tris(PAD), min(xs), max(xs), min(ys), max(ys), min(zs), max(zs), rr, [m.name for m in PAD.data.materials]))
P.save_and_export("PRP_PlinthGuard", [root, PAD], "ArtSource/Blender/PRP_PlinthGuard.blend",
                  "UnityProject/Assets/_Game/Resources/Models/Props/PRP_PlinthGuard.fbx")
P.preview_tune()
out = os.path.join(ROOT, "Evidence", "art", "PRP_PlinthGuard")
P.qc_render(out, "PRP_PlinthGuard", ITER, focus=(0, 0, 0.1), size=3.1, proxy_pos=(2.9, -2.6),
            extra=[("closeEdge", (1.6, -3.0, 1.0), (1.0, -1.3, 0.2), 34)])
