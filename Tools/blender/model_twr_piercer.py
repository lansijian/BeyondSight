"""TWR_Piercer (贯甲弩): the armour-piercing ballista. One of the three guard towers.

Until 2026-11-25 all three guards used TWR_Bolt's model, so they could only be told apart by shot colour.
This one is built to read differently in silhouette and in what it does: a siege engine, not a pavilion.
It is squat and wide. A two-tier octagonal stone block with iron straps carries a dark turntable and a bronze
A-frame; the head is a long wooden stock with a wide two-piece bow, a gold string and a heavy bolt lying ready.
Front of the head = Blender -Y. Same hierarchy as TWR_Bolt (Static, Turret with its origin on the pivot, Muzzle).

Run:  blender -b --python Tools/blender/model_twr_piercer.py     (BS_ROOT = repo root)
Out:  ArtSource/Blender/TWR_Piercer.blend, Resources/Models/Towers/TWR_Piercer.fbx, Evidence/art/TWR_Piercer/*.jpg
"""
import math
import os
import sys

sys.path.insert(0, os.path.join(os.environ["BS_ROOT"], "Tools", "blender"))
import bpy
import bs_export
import bs_model as M
import bs_render

ROOT = os.environ["BS_ROOT"]
bpy.ops.wm.read_factory_settings(use_empty=True)
bs_export.setup_scene_units()

OCT = dict(verts=8, rot_deg=22.5)   # flats face the axes
static = []

# ------------------------------------------------------------------ plinth: two tiers, low and wide
static.append(M.cyl("Plinth_T1", 1.85, 0.34, 0.00, "BS_Stone", bev=0.035, **OCT))
static.append(M.cyl("Plinth_T2", 1.55, 0.28, 0.34, "BS_StoneTrim", bev=0.03, **OCT))
for i, a in enumerate((0.0, 90.0, 180.0, 270.0)):
    x, y = math.cos(math.radians(a)), math.sin(math.radians(a))
    static.append(M.box("Strap_%d" % i, (0.30, 0.06, 0.30), (1.74 * x, 1.74 * y, 0.17), "BS_DarkMetal", rot_deg=(0, 0, a), bev=0.01))
static.append(M.ring("Plinth_inlay", 1.47, 1.40, 0.012, 0.615, "BS_Gold", verts=8, rot_deg=22.5, bev=0.0))

# ------------------------------------------------------------------ turntable and A-frame
Z_TUR = 0.62
static.append(M.cyl("Turntable", 1.02, 0.22, Z_TUR, "BS_DarkMetal", verts=16, bev=0.02))
static.append(M.ring("Turntable_band", 1.06, 0.98, 0.06, Z_TUR + 0.08, "BS_Gold", verts=16, bev=0.008))
Z_PIV = 1.56                                   # height of the axle: the Turret's origin
for s in (-1, 1):
    static.append(M.box("CheekFoot_%d" % s, (0.42, 1.12, 0.14), (0.82 * s, 0.05, Z_TUR + 0.22 + 0.07), "BS_Bronze", bev=0.015))
    static.append(M.box("Cheek_%d" % s, (0.24, 0.95, 1.02), (0.80 * s, 0.05, Z_TUR + 0.22 + 0.13 + 0.48), "BS_Bronze", rot_deg=(0, -14 * s, 0), bev=0.02))
    static.append(M.box("CheekPlate_%d" % s, (0.05, 0.70, 0.60), (0.925 * s, 0.05, Z_TUR + 0.22 + 0.13 + 0.50), "BS_DarkMetal", rot_deg=(0, -14 * s, 0), bev=0.008))
static.append(M.box("CrossBeam", (1.90, 0.28, 0.18), (0, 0.05, Z_PIV + 0.44), "BS_Bronze", bev=0.015))
static.append(M.box("CrossBeamCap", (2.02, 0.34, 0.05), (0, 0.05, Z_PIV + 0.55), "BS_Gold", bev=0.008))
axle = M.cyl("Axle", 0.17, 2.00, Z_PIV - 1.00, "BS_DarkMetal", verts=12, bev=0.01, loc_xy=(0, 0.05))
axle.rotation_euler = (0, math.radians(90), 0)   # laid across: its axis runs along X
static.append(axle)
STATIC = M.finish(static, "Static", origin=(0, 0, 0))

# ------------------------------------------------------------------ head (local to the pivot, built at its final place)
def P(x, y, z): return (x, 0.05 + y, Z_PIV + z)   # head frame: x right, -y forward, z up from the axle
head = []
head.append(M.box("Stock", (0.26, 2.75, 0.20), P(0, -0.50, 0.02), "BS_Wood", bev=0.012))
for i, yy in enumerate((-1.55, -0.65, 0.25)):
    head.append(M.box("StockBand_%d" % i, (0.30, 0.09, 0.24), P(0, yy, 0.02), "BS_Bronze", bev=0.008))
# bow: two segments a side, sweeping out and back from the stock's front end
TIP_Y = -1.85
L1, L2 = 1.00, 0.75
A1, A2 = 22.0, 58.0
tipx = math.cos(math.radians(A1)) * L1 + math.cos(math.radians(A2)) * L2
tipy = TIP_Y + math.sin(math.radians(A1)) * L1 + math.sin(math.radians(A2)) * L2
for s in (-1, 1):
    d1 = (s * math.cos(math.radians(A1)), math.sin(math.radians(A1)))
    d2 = (s * math.cos(math.radians(A2)), math.sin(math.radians(A2)))
    head.append(M.box("LimbA_%d" % s, (L1, 0.15, 0.15), P(d1[0] * L1 / 2, TIP_Y + d1[1] * L1 / 2, 0.02), "BS_DarkMetal", rot_deg=(0, 0, A1 * s), bev=0.01))
    head.append(M.box("LimbB_%d" % s, (L2, 0.13, 0.13), P(d1[0] * L1 + d2[0] * L2 / 2, TIP_Y + d1[1] * L1 + d2[1] * L2 / 2, 0.02), "BS_DarkMetal", rot_deg=(0, 0, A2 * s), bev=0.01))
    head.append(M.box("LimbTip_%d" % s, (0.17, 0.17, 0.19), P(s * tipx, tipy, 0.02), "BS_Gold", bev=0.01))
head.append(M.box("String", (2 * tipx, 0.03, 0.03), P(0, tipy, 0.02), "BS_Gold", bev=0.0))
# the bolt lying ready
head.append(M.box("BoltShaft", (0.08, 2.10, 0.08), P(0, -1.05, 0.20), "BS_Bronze", bev=0.006))
head.append(M.box("BoltFlight", (0.30, 0.26, 0.03), P(0, -0.55, 0.20), "BS_Wood", bev=0.0))
head_pyr = M.cyl("BoltHead", 0.15, 0.46, 0.0, "BS_Gold", verts=4, bev=0.0, r_top=0.0)
head_pyr.rotation_euler = (math.radians(90), 0, 0)   # built upright; laid so its point looks forward (-Y)
head_pyr.location = P(0, -2.10 - 0.23, 0.20)
winch = M.cyl("Winch", 0.17, 0.56, 0.0, "BS_DarkMetal", verts=12, bev=0.01)
winch.rotation_euler = (0, math.radians(90), 0)
winch.location = P(0, 0.75, -0.02)
head += [head_pyr, winch]
head.append(M.box("Counterweight", (0.52, 0.34, 0.40), P(0, 1.00, -0.26), "BS_DarkMetal", bev=0.015))
HEAD = M.finish(head, "Turret", origin=P(0, 0, 0))

# ------------------------------------------------------------------ hierarchy (as TWR_Bolt)
root = bpy.data.objects.new("TWR_Piercer", None); bpy.context.collection.objects.link(root)
muzzle = bpy.data.objects.new("Muzzle", None); bpy.context.collection.objects.link(muzzle)
muzzle.location = P(0, -2.45, 0.20)
for ob in (STATIC, HEAD):
    ob.parent = root
muzzle.parent = HEAD
muzzle.matrix_parent_inverse = HEAD.matrix_world.inverted()

print("[TWR_Piercer] tris static=%d head=%d total=%d  height m = %.2f  width m = %.2f" % (
    M.tri_count(STATIC), M.tri_count(HEAD), M.tri_count(STATIC) + M.tri_count(HEAD),
    max(v.co.z for v in STATIC.data.vertices), 2 * tipx + 0.2))

blend = os.path.join(ROOT, "ArtSource", "Blender", "TWR_Piercer.blend")
os.makedirs(os.path.dirname(blend), exist_ok=True)
bpy.ops.wm.save_as_mainfile(filepath=blend)
bs_export.export_fbx(os.path.join(ROOT, "UnityProject", "Assets", "_Game", "Resources", "Models", "Towers", "TWR_Piercer.fbx"),
                     objects=[root, STATIC, HEAD, muzzle])
bs_render.render_views(os.path.join(ROOT, "Evidence", "art", "TWR_Piercer"), "TWR_Piercer", focus=(0, 0, 1.2), size=5.6,
                       views=("hero34", "front", "top"), engine=os.environ.get("BS_ENGINE", "BLENDER_EEVEE"))
print("[TWR_Piercer] DONE")
