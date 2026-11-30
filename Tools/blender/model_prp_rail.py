"""PRP_RailSegment (2.0 m bronze handrail module) and PRP_RailPost (end cap post).

Origin = centre of the first post, rail runs along +X, ground z = 0, front = -Y. Posts at x = 0 and x = 1.0; the rail members stop
exactly at x = 2.0 where the NEXT module's x = 0 post covers the joint, so modules tile end to end with no seam or doubled post.
Run: blender -b --factory-startup --python Tools/blender/model_prp_rail.py   (BS_ROOT = repo root)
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

PW = 0.13                  # post shaft width
Z_TOP_RAIL = 0.78          # top rail underside
Z_BOT_RAIL = 0.20          # bottom rail top


def post(B, x, end=False):
    B.tag("post")
    # stone foot + bronze plinth + shaft
    B.box("BS_StoneTrim", (0.22, 0.22, 0.09), T(x, 0, 0.045), bev=0.012, edge_role="BS_Stone", cull=("-z",))
    B.box("BS_Bronze", (0.17, 0.17, 0.07), T(x, 0, 0.09 + 0.035), bev=0.010, edge_role="BS_Gold", cull=("-z",))
    B.box("BS_Bronze", (PW, PW, 0.72), T(x, 0, 0.16 + 0.36), bev=0.008, edge_role="BS_Gold",
          panels={"-y": (0.024, -0.010), "+y": (0.024, -0.010)}, cull=("-z", "+z"))
    for (yaw, yy) in ((270.0, -1), (90.0, 1)):                  # gold cloud scroll + jade bead on the post faces
        fr = frame(x, yy * PW / 2, 0.52, yaw)
        P.s_scroll(B, fr @ T(-0.010, 0, 0.02), 0.030, role="BS_Gold", w=0.011, t=0.008, n=6)
        B.dome("BS_Jade", 0.013, 0.012, fr @ T(-0.010, 0, -0.14) @ RY(90), seg=6, rings=2)
        B.box("BS_Gold", (0.008, 0.012, 0.16), fr @ T(-0.008, 0.038, 0.02), bev=0.0)
        B.box("BS_Gold", (0.008, 0.012, 0.16), fr @ T(-0.008, -0.038, 0.02), bev=0.0)
    for zc in (0.20, 0.80):                                     # gold bands
        B.box("BS_Gold", (PW + 0.026, PW + 0.026, 0.026), T(x, 0, zc), bev=0.004)
    # capital: flared bronze block, gold ring, lotus finial
    B.box("BS_Bronze", (0.185, 0.185, 0.09), T(x, 0, 0.88 + 0.045), bev=0.010, edge_role="BS_Gold", cull=("-z",))
    B.ring_flat("BS_Gold", 0.112, 0.082, 0.975, 0.016, seg=8, rot=22.5, xf=T(x, 0, 0), bev=0.0)
    if end:
        B.lathe("BS_Bronze", [(0.0, 0.99), (0.070, 0.995), (0.085, 1.03), (0.062, 1.075), (0.034, 1.095)], seg=8, rot=22.5,
                xf=T(x, 0, 0), edge_role="BS_Gold")
        B.ball("BS_Gold", 0.040, T(x, 0, 1.125), seg=8, rings=4)
        B.dome("BS_Jade", 0.022, 0.030, T(x, 0, 1.155), seg=8, rings=3)
        B.lathe("BS_Gold", [(0.012, 1.18), (0.006, 1.20), (0.0, 1.215)], seg=6, closed=False, xf=T(x, 0, 0))
    else:
        B.lathe("BS_Bronze", [(0.0, 0.97), (0.060, 0.975), (0.072, 1.005), (0.050, 1.040), (0.028, 1.058)], seg=8, rot=22.5,
                xf=T(x, 0, 0), edge_role="BS_Gold")
        B.ball("BS_Gold", 0.030, T(x, 0, 1.085), seg=8, rings=3)


def baluster(B, x, z0, z1):
    h = z1 - z0
    prof = [(0.020, 0.0), (0.020, 0.012), (0.012, 0.030), (0.026, 0.075), (0.026, 0.100), (0.012, 0.145),
            (0.011, h - 0.14), (0.022, h - 0.095), (0.022, h - 0.070), (0.013, h - 0.045), (0.013, h)]
    B.lathe("BS_Gold", prof, seg=6, xf=T(x, 0, z0))


def bay(B, x0, x1, last_open=False):
    """Rail members between two post centres x0 and x1 (the last bay runs on to x1 = 2.0 under the next module's post)."""
    B.tag("rail")
    L = x1 - x0
    xm = (x0 + x1) / 2
    # bottom rail: bronze bar with gold edges and a recessed field
    B.box("BS_Bronze", (L, 0.105, 0.15), T(xm, 0, 0.04 + 0.075), bev=0.010, edge_role="BS_Gold",
          panels={"-y": (0.026, -0.008), "+y": (0.026, -0.008)}, cull=("-x", "+x"))
    for (yaw, yy) in ((270.0, -1), (90.0, 1)):                  # S-scroll chain in the bottom rail field (one per half-bay)
        fb = frame(xm, yy * 0.0525, 0.115, yaw)
        for k in (-1, 0, 1):
            P.s_scroll(B, fb @ T(-0.006, k * (L - PW) * 0.30, 0), 0.026, role="BS_Gold", w=0.010, t=0.008, n=5, rot=90)
    # top rail: bronze bar + gold cap + gold underline
    B.box("BS_Bronze", (L, 0.100, 0.085), T(xm, 0, Z_TOP_RAIL + 0.0425), bev=0.010, edge_role="BS_Gold", cull=("-x", "+x"))
    B.box("BS_Gold", (L, 0.125, 0.022), T(xm, 0, Z_TOP_RAIL + 0.085 + 0.011), bev=0.005, cull=("-x", "+x"))
    B.box("BS_Gold", (L, 0.112, 0.014), T(xm, 0, Z_TOP_RAIL - 0.007), bev=0.0, cull=("-x", "+x"))
    for sy in (-1, 1):                                          # rivet row on the top rail faces
        for k in range(9):
            xr = x0 + PW / 2 + (L - PW) * (k + 0.5) / 9
            B.dome("BS_Gold", 0.0075, 0.006, T(xr, sy * 0.050, Z_TOP_RAIL + 0.0425) @ RX(-90 * sy), seg=5, rings=1)
    # baluster band: 6 vase balusters + mid bar + centre medallion
    B.tag("balusters")
    clear = L - PW
    xa = x0 + PW / 2
    for i in range(6):
        baluster(B, xa + clear * (i + 0.5) / 6, Z_BOT_RAIL, Z_TOP_RAIL - 0.014)
    B.box("BS_Gold", (L, 0.030, 0.026), T(xm, 0, 0.47), bev=0.0, cull=("-x", "+x"))
    for sy in (-1, 1):
        B.box("BS_Gold", (0.072, 0.010, 0.072), T(xm, sy * 0.020, 0.47) @ RY(45), bev=0.0)
        B.dome("BS_Jade", 0.020, 0.016, T(xm, sy * 0.026, 0.47) @ RX(-90 * sy), seg=8, rings=2)


def build_segment():
    B = Builder("Rail")
    post(B, 0.0)
    post(B, 1.0)
    bay(B, 0.0, 1.0)
    bay(B, 1.0, 2.0)
    return B


def build_post():
    B = Builder("RailPost")
    post(B, 0.0, end=True)
    # outer scroll buttress on both flanks (this post terminates a run)
    B.tag("scroll")
    for sy in (-1, 1):
        fr = frame(0.0, sy * (PW / 2 + 0.005), 0.36, 270.0 if sy < 0 else 90.0)
        P.s_scroll(B, fr @ RZ(0), 0.050, role="BS_Gold", w=0.016, t=0.010, n=7, rot=0)
    return B


def run_segment():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    P.bs_export.setup_scene_units()
    B = build_segment()
    B.report()
    ob = B.build("Rail")
    root = bpy.data.objects.new("PRP_RailSegment", None)
    bpy.context.collection.objects.link(root)
    ob.parent = root
    xs = [v.co.x for v in ob.data.vertices]
    ys = [v.co.y for v in ob.data.vertices]
    zs = [v.co.z for v in ob.data.vertices]
    print("[PRP_RailSegment] tris=%d bbox x[%.3f,%.3f] y[%.3f,%.3f] z[%.3f,%.3f] slots=%s" % (
        P.tris(ob), min(xs), max(xs), min(ys), max(ys), min(zs), max(zs), [m.name for m in ob.data.materials]))
    far = [v.co.x for v in ob.data.vertices if v.co.x > 1.5]
    print("[PRP_RailSegment] far end: max x = %.4f (must be 2.0000 so the next module's x=0 post covers the joint)" % max(far))
    P.save_and_export("PRP_RailSegment", [root, ob], "ArtSource/Blender/PRP_RailSegment.blend",
                      "UnityProject/Assets/_Game/Resources/Models/Props/PRP_RailSegment.fbx")
    P.preview_tune()
    # QC only: 2 more tiled copies + an end post, so the joint and the end cap are visible
    for k in (1, 2):
        d = ob.copy()
        d.data = ob.data
        bpy.context.collection.objects.link(d)
        d.location = (2.0 * k, 0, 0)
    out = os.path.join(ROOT, "Evidence", "art", "PRP_RailSegment")
    P.qc_render(out, "PRP_RailSegment", ITER, focus=(2.0, 0, 0.55), size=2.5, proxy_pos=(-0.9, -0.7),
                extra=[("closePost", (0.7, -0.9, 0.95), (0.55, 0, 0.62), 36), ("closeJoint", (2.6, -1.2, 1.1), (2.0, 0, 0.6), 32),
                       ("side", (-3.0, 0.0, 0.8), (0, 0, 0.6), 30)])


def run_post():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    P.bs_export.setup_scene_units()
    B = build_post()
    B.report()
    ob = B.build("RailPost")
    root = bpy.data.objects.new("PRP_RailPost", None)
    bpy.context.collection.objects.link(root)
    ob.parent = root
    xs = [v.co.x for v in ob.data.vertices]
    zs = [v.co.z for v in ob.data.vertices]
    print("[PRP_RailPost] tris=%d bbox x[%.3f,%.3f] z[0,%.3f] slots=%s" % (P.tris(ob), min(xs), max(xs), max(zs), [m.name for m in ob.data.materials]))
    P.save_and_export("PRP_RailPost", [root, ob], "ArtSource/Blender/PRP_RailPost.blend",
                      "UnityProject/Assets/_Game/Resources/Models/Props/PRP_RailPost.fbx")
    P.preview_tune()
    out = os.path.join(ROOT, "Evidence", "art", "PRP_RailPost")
    P.qc_render(out, "PRP_RailPost", ITER, focus=(0, 0, 0.6), size=1.3, proxy_pos=(-0.7, -0.5),
                extra=[("closeTop", (0.5, -0.6, 1.05), (0, 0, 0.9), 34)])


which = os.environ.get("BS_ONLY", "")
if which in ("", "seg"):
    run_segment()
if which in ("", "post"):
    run_post()
