"""TWR_Frost (掌霜仪): the frost instrument. One of the three guard towers.

Until 2026-11-25 all three guards used TWR_Bolt's model, so they could only be told apart by shot colour.
This one is the opposite of the ballista: tall and thin. One low octagonal stone tier carries a lathed bronze
column banded with gold and ribbed with dark metal; on top a turntable with three bronze struts holding a gold
halo, and inside the halo a floating ice crystal. Front of the head = Blender -Y.
Same hierarchy as TWR_Bolt (Static, Turret with its origin on the pivot, Muzzle).

Run:  blender -b --python Tools/blender/model_twr_frost.py     (BS_ROOT = repo root)
Out:  ArtSource/Blender/TWR_Frost.blend, Resources/Models/Towers/TWR_Frost.fbx, Evidence/art/TWR_Frost/*.jpg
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

# ------------------------------------------------------------------ plinth: one tier
static.append(M.cyl("Plinth", 1.50, 0.28, 0.00, "BS_Stone", bev=0.035, **OCT))
static.append(M.ring("Plinth_inlay", 1.42, 1.35, 0.012, 0.275, "BS_Gold", verts=8, rot_deg=22.5, bev=0.0))
M.around("stud", 8, 1.22, lambda i, a, x, y: static.append(
    M.cyl("Stud_%d" % i, 0.07, 0.05, 0.28, "BS_Bronze", verts=8, bev=0.0, loc_xy=(x, y))), start_deg=22.5)

# ------------------------------------------------------------------ column
static.append(M.cyl("Foot", 0.62, 0.30, 0.28, "BS_Bronze", verts=16, bev=0.02, r_top=0.46))
Z_SHAFT = 0.58
H_SHAFT = 1.62
static.append(M.cyl("Shaft", 0.21, H_SHAFT, Z_SHAFT, "BS_Bronze", verts=12, bev=0.012))
for i, z in enumerate((0.84, 1.30, 1.76, 2.08)):
    static.append(M.ring("ShaftBand_%d" % i, 0.26, 0.19, 0.06, z, "BS_Gold", verts=12, bev=0.008))
M.around("srib", 6, 0.215, lambda i, a, x, y: static.append(
    M.box("SRib_%d" % i, (0.06, 0.10, 1.14), (x, y, 1.30), "BS_DarkMetal", rot_deg=(0, 0, a), bev=0.006)), start_deg=30.0)
STATIC = M.finish(static, "Static", origin=(0, 0, 0))

# ------------------------------------------------------------------ head (local to the pivot, built at its final place)
Z_TOP = Z_SHAFT + H_SHAFT                     # top of the column: the Turret's origin
def P(x, y, z): return (x, y, Z_TOP + z)
head = []
head.append(M.cyl("Collar", 0.36, 0.16, Z_TOP, "BS_Bronze", verts=16, bev=0.012))
head.append(M.ring("CollarGold", 0.38, 0.31, 0.035, Z_TOP + 0.16, "BS_Gold", verts=16, bev=0.006))
# three struts lean outward from the collar to the halo
R0, R1, ZB, ZT = 0.31, 0.61, 0.16, 0.84
TILT = math.degrees(math.atan2(R1 - R0, ZT - ZB))
for i in range(3):
    a = 120.0 * i + 60.0
    ar = math.radians(a)
    head.append(M.box("Strut_%d" % i, (0.09, 0.09, math.hypot(R1 - R0, ZT - ZB)), P((R0 + R1) / 2 * math.cos(ar), (R0 + R1) / 2 * math.sin(ar), (ZB + ZT) / 2),
                      "BS_Bronze", rot_deg=(TILT, 0, a + 90.0), bev=0.008))
head.append(M.torus("Halo", 0.62, 0.035, P(0, 0, ZT), "BS_Gold", major_seg=32))
head.append(M.torus("HaloTilt", 0.47, 0.025, P(0, 0, ZT), "BS_Gold", rot_deg=(60, 0, 30), major_seg=24))
head.append(M.sphere("Crystal", 0.30, P(0, 0, ZT), "BS_FrostGlow", seg=6, rings=4, scale=(0.8, 0.8, 1.6)))
head.append(M.cyl("Finial", 0.035, 0.34, Z_TOP + 1.36, "BS_Gold", verts=6, bev=0.0, r_top=0.004))
HEAD = M.finish(head, "Turret", origin=P(0, 0, 0))

# ------------------------------------------------------------------ hierarchy (as TWR_Bolt)
root = bpy.data.objects.new("TWR_Frost", None); bpy.context.collection.objects.link(root)
muzzle = bpy.data.objects.new("Muzzle", None); bpy.context.collection.objects.link(muzzle)
muzzle.location = P(0, -0.55, ZT)
for ob in (STATIC, HEAD):
    ob.parent = root
muzzle.parent = HEAD
muzzle.matrix_parent_inverse = HEAD.matrix_world.inverted()

print("[TWR_Frost] tris static=%d head=%d total=%d  height m = %.2f" % (
    M.tri_count(STATIC), M.tri_count(HEAD), M.tri_count(STATIC) + M.tri_count(HEAD), max(v.co.z for v in HEAD.data.vertices)))

blend = os.path.join(ROOT, "ArtSource", "Blender", "TWR_Frost.blend")
os.makedirs(os.path.dirname(blend), exist_ok=True)
bpy.ops.wm.save_as_mainfile(filepath=blend)
bs_export.export_fbx(os.path.join(ROOT, "UnityProject", "Assets", "_Game", "Resources", "Models", "Towers", "TWR_Frost.fbx"),
                     objects=[root, STATIC, HEAD, muzzle])
bs_render.render_views(os.path.join(ROOT, "Evidence", "art", "TWR_Frost"), "TWR_Frost", focus=(0, 0, 1.8), size=5.2,
                       views=("hero34", "front", "top"), engine=os.environ.get("BS_ENGINE", "BLENDER_EEVEE"))
print("[TWR_Frost] DONE")
