"""PRP_Tree_Blossom - stylised blossom tree (bonsai-like, as on the REF01 island rims). Geometry only: no icosphere foliage, no alpha blobs.

Children: 'Trunk' (planter + trunk + roots + branches; BS_StoneBase/StoneTrim/Wood, UV0 in metres) and 'Crown'
(cards only; BS_Blossom, BS_BlossomDeep, BS_Leaf, UV0 0..1 per card). A blossom = 5 cupped kite petals + a small deep-pink centre;
leaves are single kite cards. Cards are single-sided quads: Unity must render the Crown materials with Cull Off.
Cluster layout is a golden-angle (Fibonacci) sphere distribution around deliberate branch anchors, not random scatter.
Front = -Y, pivot at the ground centre of the planter. Run: blender -b --factory-startup --python Tools/blender/model_prp_tree.py
"""
import math
import os
import sys

sys.path.insert(0, os.path.join(os.environ["BS_ROOT"], "Tools", "blender"))
import bpy
import bmesh
from mathutils import Vector, Matrix
import props_lib as P
from props_lib import T, RX, RY, RZ, I4, Builder, polar, frame

ROOT = P.ROOT
ITER = os.environ.get("BS_ITER", "v1")
bpy.ops.wm.read_factory_settings(use_empty=True)
P.bs_export.setup_scene_units()

GA = math.pi * (3.0 - math.sqrt(5.0))               # golden angle (rad)
ZP = 0.22                                           # planter top

# ============================================================================================ cards
class Cards:
    def __init__(self):
        self.V, self.F, self.UV, self.MI, self.slots = [], [], [], [], []

    def slot(self, role):
        if role not in self.slots:
            self.slots.append(role)
        return self.slots.index(role)

    def quad(self, pts, uvs, role):
        b = len(self.V)
        self.V.extend([tuple(p) for p in pts])
        self.F.append([b, b + 1, b + 2, b + 3])
        self.UV.append(uvs)
        self.MI.append(self.slot(role))

    def blossom(self, centre, normal, size, roll_deg, deep=False):
        """5 cupped petals around `centre`, facing `normal`, plus a small centre card."""
        q = Vector(normal).normalized().to_track_quat("Z", "Y").to_matrix()
        rl = Matrix.Rotation(math.radians(roll_deg), 3, "Z")
        M = q @ rl
        L = size
        role = "BS_BlossomDeep" if deep else "BS_Blossom"
        c = Vector(centre)
        for k in range(5):
            a = math.radians(72.0 * k)
            d = Vector((math.cos(a), math.sin(a), 0))
            pp = Vector((-math.sin(a), math.cos(a), 0))
            z = Vector((0, 0, 1))
            s1 = d * L * 0.55 + pp * L * 0.46 + z * L * 0.10
            tip = d * L + z * L * 0.30
            s2 = d * L * 0.55 - pp * L * 0.46 + z * L * 0.10
            pts = [c + M @ Vector((0, 0, 0)), c + M @ s2, c + M @ tip, c + M @ s1]
            self.quad(pts, [(0.5, 0.0), (1.0, 0.45), (0.5, 1.0), (0.0, 0.45)], role)
        if (len(self.F) // 5) % 2 == 1 and not deep:
            return
        cs = L * 0.20
        zc = L * 0.16
        pts = [c + M @ Vector((cs, 0, zc)), c + M @ Vector((0, cs, zc)), c + M @ Vector((-cs, 0, zc)), c + M @ Vector((0, -cs, zc))]
        self.quad(pts, [(1, 0.5), (0.5, 1), (0, 0.5), (0.5, 0)], "BS_BlossomDeep" if not deep else "BS_Leaf")

    def leaf(self, base, normal, roll_deg, length=0.17, width=0.052):
        q = Vector(normal).normalized().to_track_quat("Z", "Y").to_matrix() @ Matrix.Rotation(math.radians(roll_deg), 3, "Z")
        b = Vector(base)
        pts = [b, b + q @ Vector((width, length * 0.50, length * 0.10)), b + q @ Vector((0, length, length * 0.30)),
               b + q @ Vector((-width, length * 0.50, length * 0.10))]
        # winding so the front (outward) face is the lit face
        self.quad([pts[0], pts[3], pts[2], pts[1]], [(0.5, 0.0), (0.0, 0.45), (0.5, 1.0), (1.0, 0.45)], "BS_Leaf")

    def cluster(self, c, radius, n_flowers, n_leaves, size=0.075, squash=0.72, phase=0.0, deep_every=5, down=0.0):
        c = Vector(c)
        for i in range(n_flowers):
            y = 1.0 - 2.0 * (i + 0.5) / n_flowers
            r = math.sqrt(max(0.0, 1.0 - y * y))
            th = i * GA + phase
            d = Vector((math.cos(th) * r, math.sin(th) * r, y * squash))
            rad = radius * (0.80 + 0.20 * ((i * 0.618034) % 1.0))
            pos = c + d * rad - Vector((0, 0, down * (1.0 - y)))
            n = Vector((d.x, d.y, d.z / max(squash, 0.01))).normalized()
            self.blossom(pos, n, size * (0.9 + 0.25 * ((i * 0.381966) % 1.0)), math.degrees(i * GA), deep=(i % deep_every == deep_every - 1))
        for i in range(n_leaves):
            y = 1.0 - 2.0 * (i + 0.5) / n_leaves
            r = math.sqrt(max(0.0, 1.0 - y * y))
            th = i * GA + phase + 1.1
            d = Vector((math.cos(th) * r, math.sin(th) * r, y * squash))
            pos = c + d * radius * 0.60
            n = Vector((d.x, d.y, d.z / max(squash, 0.01))).normalized()
            self.leaf(pos, n, math.degrees(i * GA * 2.0))

    def build(self, name):
        me = bpy.data.meshes.new(name)
        me.from_pydata(self.V, [], self.F)
        for r in self.slots:
            me.materials.append(P.bmat.get(r))
        me.polygons.foreach_set("material_index", self.MI)
        me.uv_layers.new(name="UVMap")
        uvl = me.uv_layers[0].data
        for pi, poly in enumerate(me.polygons):
            for li, uv in zip(poly.loop_indices, self.UV[pi]):
                uvl[li].uv = uv
        me.update()
        ob = bpy.data.objects.new(name, me)
        bpy.context.collection.objects.link(ob)
        return ob


# ============================================================================================ trunk + branches
B = Builder("Trunk")
B.tag("planter")
P.octa_prism(B, 1.00, 0.0, 0.14, "BS_StoneBase", 0.018, "BS_StoneTrim")
B.ring_flat("BS_StoneTrim", 0.98 / math.cos(math.radians(22.5)), 0.82 / math.cos(math.radians(22.5)), 0.14, ZP - 0.14, seg=8, rot=22.5, bev=0.012,
            edge_role="BS_Stone")
B.ring_flat("BS_Gold", 0.80 / math.cos(math.radians(22.5)) , 0.78 / math.cos(math.radians(22.5)), ZP - 0.004, 0.008, seg=8, rot=22.5, bev=0.0)
B.lathe("BS_Wood", [(0.0, ZP - 0.03), (0.80, ZP - 0.03), (0.80, ZP - 0.012), (0.0, ZP - 0.0)], seg=24)           # soil
for (k, a, fr) in P.octagon_frames(1.00, 0.07, 0.0):
    B.box("BS_StoneTrim", (0.03, 0.62, 0.06), fr, bev=0.0, panels={"+x": (0.02, -0.008)}, panel_role="BS_Stone", cull=("-x",))
    if k % 2 == 0:
        P.plaque(B, fr @ T(0.014, 0, 0.0), 0.22, 0.075, t=0.02, motif="lozenge")

B.tag("trunk")
TR = P.bezier((0.0, 0.0, ZP), (0.12, -0.10, 1.10), (-0.38, 0.10, 1.90), (0.10, 0.14, 2.80), 16)


def at(path, t):
    f = t * (len(path) - 1)
    i = min(int(f), len(path) - 2)
    return path[i].lerp(path[i + 1], f - i)


sc = [0.045 + 0.215 * (1.0 - i / 16.0) ** 1.7 + 0.014 * math.sin(i * 1.7) * (1.0 - i / 16.0) for i in range(17)]
B.sweep("BS_Wood", TR, P.circ_profile(1.0, 8), up=(0, 1, 0), scales=sc, caps=True)
for k in range(5):                                          # root flares into the soil
    a = math.radians(30.0 + 72.0 * k + 18.0)
    d = Vector((math.cos(a), math.sin(a), 0))
    p0 = Vector((0, 0, ZP + 0.50)) + d * 0.04
    path = P.bezier(p0, p0 + d * 0.10 - Vector((0, 0, 0.18)), p0 + d * 0.30 - Vector((0, 0, 0.40)), Vector((0, 0, ZP - 0.01)) + d * 0.52, 8)
    B.sweep("BS_Wood", path, P.circ_profile(1.0, 6), up=(0, 0, 1), scales=[0.085 - 0.045 * i / 8 for i in range(9)], caps=True)


def branch(p0, yaw, L, rise, droop, r0, r1, n=10):
    h = Vector((math.cos(math.radians(yaw)), math.sin(math.radians(yaw)), 0))
    z = Vector((0, 0, 1))
    start = Vector(p0) - h * 0.05
    p1 = start + h * L * 0.28 + z * rise * 0.95
    p2 = start + h * L * 0.68 + z * rise * 1.15
    p3 = start + h * L + z * (rise * 0.85 - droop)
    path = P.bezier(start, p1, p2, p3, n)
    B.sweep("BS_Wood", path, P.circ_profile(1.0, 6), up=(0, 0, 1), scales=[r0 + (r1 - r0) * (i / n) ** 0.75 for i in range(n + 1)], caps=True)
    return path


CR = Cards()
# main branches: (trunk fraction, yaw, length, rise, droop, base radius)
mains = [(0.42, 215.0, 1.55, 0.50, 0.00, 0.075),     # lower left, long, reaches out
         (0.52, 70.0, 1.30, 0.42, 0.05, 0.068),
         (0.62, 335.0, 1.50, 0.46, 0.10, 0.068),
         (0.72, 150.0, 1.30, 0.55, 0.00, 0.060),
         (0.82, 255.0, 1.05, 0.62, 0.00, 0.055),
         (0.90, 15.0, 1.00, 0.60, 0.00, 0.050)]
B.tag("branches")
for (i, (tf, yaw, L, rise, droop, r0)) in enumerate(mains):
    anchor = at(TR, tf)
    path = branch(anchor, yaw, L, rise, droop, r0, r0 * 0.38, 12)
    tip = path[-1]
    CR.cluster(tip + Vector((0, 0, 0.05)), 0.64, 44, 18, size=0.104, phase=i * 0.9, down=0.06, squash=0.62)
    mid = at(path, 0.62)
    CR.cluster(mid + Vector((0, 0, 0.18)), 0.42, 19, 9, size=0.096, phase=i * 0.5 + 2.0, down=0.03, squash=0.62)
    for (j, (tt, dyaw, ls)) in enumerate(((0.50, 48.0, 0.62), (0.74, -50.0, 0.50))):
        a_pt = at(path, tt)
        sp = branch(a_pt, yaw + dyaw, L * ls, rise * 0.45, 0.0 if j else 0.04, r0 * 0.40, r0 * 0.20, 7)
        CR.cluster(sp[-1] + Vector((0, 0, 0.04)), 0.42, 22, 9, size=0.094, phase=i * 0.7 + j, down=0.04, squash=0.62)
# leader: trunk top crown
top = TR[-1]
CR.cluster(top + Vector((0.0, 0.0, 0.34)), 0.78, 52, 20, size=0.108, phase=0.3, squash=0.66)
CR.cluster(top + Vector((-0.30, 0.1, 0.00)), 0.50, 20, 9, size=0.098, phase=1.2, squash=0.66)
for (i, (cx, cy, cz, rr)) in enumerate(((-0.55, 0.20, 2.35, 0.55), (0.45, -0.25, 2.55, 0.52), (0.10, 0.45, 2.75, 0.50), (-0.70, -0.35, 2.80, 0.45))):
    CR.cluster(Vector((cx, cy, cz)), rr, 20, 9, size=0.096, phase=2.3 + i, squash=0.75)
# a few cards dropped below the lowest branch (falling petals read as scale)
for i in range(7):
    a = i * GA
    pos = Vector((1.15 * math.cos(a) * (0.55 + 0.45 * ((i * 0.618) % 1)), 1.15 * math.sin(a) * (0.55 + 0.45 * ((i * 0.618) % 1)), ZP + 0.012))
    CR.blossom(pos, (0, 0, 1), 0.060, math.degrees(i * GA), deep=(i % 3 == 0))

TRUNK = B.build("Trunk")
B.report()
CROWN = CR.build("Crown")
root = bpy.data.objects.new("PRP_Tree_Blossom", None)
bpy.context.collection.objects.link(root)
TRUNK.parent = root
CROWN.parent = root


def box(ob):
    ws = [ob.matrix_world @ v.co for v in ob.data.vertices]
    return [min(w[i] for w in ws) for i in range(3)], [max(w[i] for w in ws) for i in range(3)]


tt, ct = P.tris(TRUNK), P.tris(CROWN)
lo, hi = box(TRUNK)
clo, chi = box(CROWN)
print("[Tree] tris trunk=%d crown=%d total=%d  blossoms~%d" % (tt, ct, tt + ct, sum(1 for m in CR.MI if CR.slots[m] == "BS_BlossomDeep") + sum(1 for m in CR.MI if CR.slots[m] == "BS_Blossom") // 5))
print("[Tree] trunk bbox lo=%s hi=%s" % (tuple(round(v, 2) for v in lo), tuple(round(v, 2) for v in hi)))
print("[Tree] crown bbox lo=%s hi=%s  height=%.2f radius=%.2f" % (tuple(round(v, 2) for v in clo), tuple(round(v, 2) for v in chi), chi[2], max(abs(clo[0]), abs(clo[1]), abs(chi[0]), abs(chi[1]))))
print("[Tree] slots trunk=%s crown=%s" % ([m.name for m in TRUNK.data.materials], [m.name for m in CROWN.data.materials]))
P.save_and_export("PRP_Tree_Blossom", [root, TRUNK, CROWN], "ArtSource/Blender/PRP_Tree_Blossom.blend",
                  "UnityProject/Assets/_Game/Resources/Models/Props/PRP_Tree_Blossom.fbx")
P.preview_tune()
out = os.path.join(ROOT, "Evidence", "art", "PRP_Tree_Blossom")
P.qc_render(out, "PRP_Tree_Blossom", ITER, focus=(0, 0, 1.75), size=4.3, proxy_pos=(2.9, -2.2),
            extra=[("closeCrown", (2.4, -2.8, 3.6), (0.2, 0, 3.3), 36), ("closeBase", (1.9, -2.0, 1.2), (0, 0, 0.8), 36)])
