"""TWR_Bolt (震弩) - hero tower. Modelled from REF03/REF04 tower crops (ArtSource/ConceptPaintover/ref_crops).

Read from the reference: stepped OCTAGONAL stone plinth with inset panels and small bronze plaques;
banded bronze drum with vertical ribs and rivets; railed collar; upper drum with warm lantern windows;
gold cornice; jade crystal crown. Added for gameplay: a rotating head (bronze cradle, gold armillary ring,
twin barrels) so aim, charge and recoil are readable. Front of the head = Blender -Y.

Run:  blender -b --python Tools/blender/model_twr_bolt.py     (BS_ROOT = repo root)
Out:  ArtSource/Blender/TWR_Bolt.blend, Resources/Models/Towers/TWR_Bolt.fbx, Evidence/art/TWR_Bolt/*.jpg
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

# ------------------------------------------------------------------ plinth (3 tiers)
tiers = [("T1", 1.75, 0.00, 0.38, "BS_Stone"), ("T2", 1.50, 0.38, 0.32, "BS_Stone"), ("T3", 1.25, 0.70, 0.26, "BS_StoneTrim")]
for n, r, z0, h, role in tiers:
    static.append(M.cyl("Plinth_" + n, r, h, z0, role, bev=0.035, **OCT))
# inset panels + plaques on tier 1 and tier 2 faces
for n, r, z0, h, role in tiers[:2]:
    apo = r * math.cos(math.radians(22.5))
    wid = 2 * r * math.sin(math.radians(22.5)) * 0.62
    def panel(i, a, x, y, n=n, apo=apo, wid=wid, z0=z0, h=h):
        c = (apo + 0.012) / apo
        p = M.box("Panel_%s_%d" % (n, i), (0.05, wid, h * 0.58), (x * c, y * c, z0 + h * 0.5), "BS_StoneTrim", rot_deg=(0, 0, a), bev=0.01)
        static.append(p)
        if n == "T1" and i % 2 == 0:
            c2 = (apo + 0.04) / apo
            static.append(M.box("Plaque_%d" % i, (0.03, 0.22, 0.16), (x * c2, y * c2, z0 + h * 0.5), "BS_Bronze", rot_deg=(0, 0, a), bev=0.008))
    M.around("p", 8, apo, panel)

# gold inlay line on the top slab edge
static.append(M.ring("Plinth_inlay", 1.18, 1.12, 0.012, 0.955, "BS_Gold", verts=8, rot_deg=22.5, bev=0.0))

# ------------------------------------------------------------------ lower bronze drum
Z_BODY = 0.96
static.append(M.cyl("Drum_low", 0.82, 0.62, Z_BODY, "BS_Bronze", verts=16, bev=0.02))
static.append(M.ring("Drum_low_foot", 0.90, 0.0 + 0.78, 0.07, Z_BODY, "BS_Gold", verts=16, bev=0.01))
static.append(M.ring("Drum_low_band", 0.88, 0.78, 0.07, Z_BODY + 0.55, "BS_Gold", verts=16, bev=0.01))
M.around("rib", 8, 0.84, lambda i, a, x, y: static.append(
    M.box("Rib_%d" % i, (0.10, 0.20, 0.50), (x, y, Z_BODY + 0.31), "BS_DarkMetal", rot_deg=(0, 0, a), bev=0.012)), start_deg=22.5)
M.around("riv", 16, 0.835, lambda i, a, x, y: static.append(
    M.sphere("Riv_%d" % i, 0.022, (x, y, Z_BODY + 0.50), "BS_Gold", seg=6, rings=3)), start_deg=11.25)

# ------------------------------------------------------------------ railed collar
Z_COL = Z_BODY + 0.62
static.append(M.ring("Collar", 1.12, 0.66, 0.15, Z_COL, "BS_Bronze", verts=16, bev=0.02))
M.around("post", 16, 1.06, lambda i, a, x, y: static.append(
    M.cyl("Post_%d" % i, 0.025, 0.30, Z_COL + 0.15, "BS_Gold", verts=6, bev=0.0, loc_xy=(x, y))))
static.append(M.ring("Rail", 1.10, 1.02, 0.045, Z_COL + 0.45, "BS_Gold", verts=16, bev=0.008))

# ------------------------------------------------------------------ upper drum with lantern windows
Z_UP = Z_COL + 0.15
static.append(M.cyl("Drum_up", 0.66, 0.76, Z_UP, "BS_Bronze", verts=16, bev=0.02))
static.append(M.ring("Drum_up_band", 0.71, 0.62, 0.06, Z_UP + 0.04, "BS_Gold", verts=16, bev=0.008))
for i in range(4):
    a = 90.0 * i
    x, y = math.cos(math.radians(a)), math.sin(math.radians(a))
    static.append(M.box("WinFrame_%d" % i, (0.06, 0.30, 0.46), (0.665 * x, 0.665 * y, Z_UP + 0.42), "BS_Gold", rot_deg=(0, 0, a), bev=0.01))
    static.append(M.box("WinGlow_%d" % i, (0.05, 0.20, 0.34), (0.69 * x, 0.69 * y, Z_UP + 0.42), "BS_LanternGlow", rot_deg=(0, 0, a), bev=0.0))
M.around("rib2", 8, 0.67, lambda i, a, x, y: static.append(
    M.box("Rib2_%d" % i, (0.08, 0.14, 0.52), (x, y, Z_UP + 0.42), "BS_DarkMetal", rot_deg=(0, 0, a), bev=0.01)), start_deg=45.0)

# ------------------------------------------------------------------ cornice
Z_COR = Z_UP + 0.76
static.append(M.cyl("Cornice", 0.86, 0.13, Z_COR, "BS_Bronze", verts=16, bev=0.02, r_top=0.80))
static.append(M.ring("Cornice_gold", 0.88, 0.80, 0.04, Z_COR + 0.13, "BS_Gold", verts=16, bev=0.008))
M.around("lamp", 4, 0.93, lambda i, a, x, y: (
    static.append(M.cyl("LampBody_%d" % i, 0.07, 0.20, Z_COR - 0.07, "BS_LanternGlow", verts=8, bev=0.0, loc_xy=(x, y))),
    static.append(M.cyl("LampCap_%d" % i, 0.09, 0.04, Z_COR + 0.13, "BS_Gold", verts=8, bev=0.005, loc_xy=(x, y)))), start_deg=45.0)

STATIC = M.finish(static, "Static", origin=(0, 0, 0))

# ------------------------------------------------------------------ rotating head (local, built around origin then moved)
Z_HEAD = Z_COR + 0.17
head = []
def hz(z): return z   # head parts are built at their final Z so UV metres stay world-consistent
head.append(M.cyl("Cradle", 0.52, 0.12, Z_HEAD, "BS_Bronze", verts=16, bev=0.015))
head.append(M.ring("Cradle_gold", 0.54, 0.46, 0.035, Z_HEAD + 0.12, "BS_Gold", verts=16, bev=0.006))
head.append(M.sphere("Crystal", 0.30, (0, 0, Z_HEAD + 0.62), "BS_JadeGlow", seg=6, rings=4, scale=(0.85, 0.85, 1.55)))
head.append(M.torus("Armillary", 0.50, 0.028, (0, 0, Z_HEAD + 0.62), "BS_Gold", rot_deg=(90, 0, 0), major_seg=28))
head.append(M.torus("Armillary2", 0.40, 0.022, (0, 0, Z_HEAD + 0.62), "BS_Gold", rot_deg=(90, 0, 60), major_seg=24))
head.append(M.cyl("Finial", 0.035, 0.30, Z_HEAD + 1.05, "BS_Gold", verts=6, bev=0.0, r_top=0.005))
for s in (-1, 1):
    head.append(M.box("Barrel_%d" % s, (0.13, 0.95, 0.13), (0.20 * s, -0.62, Z_HEAD + 0.30), "BS_Bronze", bev=0.015))
    head.append(M.box("BarrelTip_%d" % s, (0.17, 0.10, 0.17), (0.20 * s, -1.12, Z_HEAD + 0.30), "BS_Gold", bev=0.01))
    head.append(M.box("Arm_%d" % s, (0.10, 0.10, 0.62), (0.36 * s, -0.05, Z_HEAD + 0.36), "BS_Bronze", rot_deg=(0, 12 * s, 0), bev=0.012))
HEAD = M.finish(head, "Turret", origin=(0, 0, Z_HEAD))

# ------------------------------------------------------------------ hierarchy
root = bpy.data.objects.new("TWR_Bolt", None); bpy.context.collection.objects.link(root)
muzzle = bpy.data.objects.new("Muzzle", None); bpy.context.collection.objects.link(muzzle)
muzzle.location = (0, -1.2, Z_HEAD + 0.30)
for ob in (STATIC, HEAD):
    ob.parent = root
muzzle.parent = HEAD
muzzle.matrix_parent_inverse = HEAD.matrix_world.inverted()

tris = M.tri_count(STATIC) + M.tri_count(HEAD)
print("[TWR_Bolt] tris static=%d head=%d total=%d  slots static=%d head=%d" % (
    M.tri_count(STATIC), M.tri_count(HEAD), tris, len(STATIC.data.materials), len(HEAD.data.materials)))
print("[TWR_Bolt] height m =", round(max(v.co.z for v in HEAD.data.vertices), 2))

blend = os.path.join(ROOT, "ArtSource", "Blender", "TWR_Bolt.blend")
os.makedirs(os.path.dirname(blend), exist_ok=True)
bpy.ops.wm.save_as_mainfile(filepath=blend)
bs_export.export_fbx(os.path.join(ROOT, "UnityProject", "Assets", "_Game", "Resources", "Models", "Towers", "TWR_Bolt.fbx"),
                     objects=[root, STATIC, HEAD, muzzle])
bs_render.render_views(os.path.join(ROOT, "Evidence", "art", "TWR_Bolt"), "TWR_Bolt", focus=(0, 0, 1.9), size=6.2,
                       views=("hero34", "front", "top"), engine=os.environ.get("BS_ENGINE", "BLENDER_EEVEE"))
