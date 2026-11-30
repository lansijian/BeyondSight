"""PRP_LanternPost (1.9 m, hanging lantern on a swan-neck arm) and PRP_LanternPost_Short (1.0 m, standing lantern).

Front = -Y, pivot at ground centre. The lantern glow is BS_LanternGlow, the cage/frame BS_Gold + BS_Bronze.
Run: blender -b --factory-startup --python Tools/blender/model_prp_lanternpost.py   (BS_ROOT = repo root)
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
ONLY = os.environ.get("BS_ONLY", "")


def base_stack(B, scale=1.0, tall=True):
    """Stepped octagonal stone footing + bronze pedestal. Returns z of the pedestal top."""
    B.tag("base")
    s = scale
    P.octa_prism(B, 0.30 * s, 0.0, 0.11 * s, "BS_StoneBase", 0.012 * s, "BS_StoneTrim")
    P.octa_prism(B, 0.24 * s, 0.11 * s, 0.24 * s, "BS_Stone", 0.010 * s, "BS_StoneTrim")
    P.octa_prism(B, 0.185 * s, 0.24 * s, 0.33 * s, "BS_StoneTrim", 0.010 * s, "BS_Stone")
    for (k, a, fr) in P.octagon_frames(0.24 * s, 0.175 * s, 0.0):
        B.box("BS_StoneTrim", (0.02, 0.17 * s, 0.075 * s), fr, bev=0.0, panels={"+x": (0.016, -0.006)},
              panel_role="BS_Stone", cull=("-x",))
    for (k, a, fr) in P.octagon_frames(0.30 * s, 0.055 * s, 0.0):
        if k % 2 == 0:
            B.box("BS_StoneTrim", (0.016, 0.20 * s, 0.05 * s), fr, bev=0.0, panels={"+x": (0.012, -0.005)},
                  panel_role="BS_Stone", cull=("-x",))
    # front bronze plaque with a lozenge inlay, and a gold line round the top slab
    fr = frame(0, -0.24 * s * math.cos(math.radians(0.0)), 0.175 * s, 270.0)
    P.plaque(B, fr @ T(0.0, 0, 0.0), 0.20 * s, 0.085 * s, t=0.02, motif="lozenge")
    B.ring_flat("BS_Gold", 0.185 * s / math.cos(math.radians(22.5)) - 0.012, 0.185 * s / math.cos(math.radians(22.5)) - 0.03,
                0.33 * s - 0.003, 0.008, seg=8, rot=22.5, bev=0.0)
    z0 = 0.33 * s
    # bronze pedestal: flared foot, gold band, shaft stub
    B.lathe("BS_Bronze", [(0.150 * s, z0), (0.150 * s, z0 + 0.02 * s), (0.118 * s, z0 + 0.05 * s), (0.098 * s, z0 + 0.11 * s),
                          (0.098 * s, z0 + 0.15 * s), (0.118 * s, z0 + 0.165 * s), (0.118 * s, z0 + 0.18 * s)],
            seg=8, rot=22.5, edge_role="BS_Gold", bev=0.0)
    B.ring_flat("BS_Gold", 0.128 * s, 0.100 * s, z0 + 0.178 * s, 0.014 * s, seg=8, rot=22.5, bev=0.0)
    return z0 + 0.192 * s


def finial(B, z, s=1.0, jade=True):
    B.lathe("BS_Bronze", [(0.0, z), (0.055 * s, z + 0.005 * s), (0.065 * s, z + 0.03 * s), (0.04 * s, z + 0.06 * s),
                          (0.026 * s, z + 0.075 * s)], seg=8)
    B.ball("BS_Gold", 0.036 * s, T(0, 0, z + 0.105 * s), seg=8, rings=4)
    B.lathe("BS_Gold", [(0.018 * s, z + 0.135 * s), (0.008 * s, z + 0.17 * s), (0.0, z + 0.20 * s)], seg=6, closed=False)
    if jade:
        B.dome("BS_Jade", 0.022 * s, 0.026 * s, T(0, 0, z + 0.14 * s), seg=8, rings=3)


def build_tall():
    B = Builder("Post")
    zb = base_stack(B, 1.0)
    B.tag("shaft")
    ZT = 1.55                                             # shaft top / capital start
    prof = [(0.062, zb), (0.056, zb + 0.30), (0.050, zb + 0.70), (0.046, ZT)]
    B.lathe("BS_Bronze", prof, seg=8, rot=22.5, bev=0.0)
    for zc, r in ((zb + 0.015, 0.082), (zb + 0.36, 0.070), (1.00, 0.066), (1.32, 0.066), (ZT, 0.074)):
        B.lathe("BS_Gold", [(r - 0.03, zc - 0.022), (r, zc - 0.012), (r, zc + 0.012), (r - 0.03, zc + 0.022)], seg=8, rot=22.5)
    for a in (0, 90, 180, 270):
        x, y = polar(0.050, a)
        B.box("BS_Gold", (0.012, 0.016, 0.60), frame(x, y, zb + 0.60, a), bev=0.0)
    fr = frame(0, -0.056, 1.16, 270.0)
    B.box("BS_Gold", (0.012, 0.075, 0.075), fr @ RX(45), bev=0.0)
    B.dome("BS_Jade", 0.020, 0.018, fr @ T(0.004, 0, 0) @ RY(90), seg=8, rings=3)
    # capital + finial
    B.lathe("BS_Bronze", [(0.046, ZT), (0.085, ZT + 0.025), (0.095, ZT + 0.06), (0.085, ZT + 0.105), (0.060, ZT + 0.13)], seg=8,
            rot=22.5, edge_role="BS_Gold")
    B.ring_flat("BS_Gold", 0.100, 0.082, ZT + 0.058, 0.016, seg=8, rot=22.5, bev=0.0)
    finial(B, ZT + 0.13, 1.0)
    # ---- bracket arm: swan neck from the capital, S-scroll brace beneath it, chain + lantern
    B.tag("arm")
    za = ZT + 0.065
    P.swan_arm(B, T(0, 0, 0), [(0.05, 0, za), (0.22, 0, za), (0.34, 0, za + 0.17), (0.42, 0, za + 0.07)], r=0.020, n=14, taper=0.8)
    B.ball("BS_Gold", 0.030, T(0.42, 0, za + 0.062), seg=8, rings=4)
    B.dome("BS_Gold", 0.028, 0.030, T(0.05, 0, za) @ RY(-90), seg=8, rings=3)
    # brace: curled bronze strap from the shaft up to the arm (one scroll curl, no stray plate)
    brace = P.bezier((0.046, 0, ZT - 0.17), (0.17, 0, ZT - 0.17), (0.24, 0, ZT - 0.02), (0.30, 0, za + 0.075), 12)
    B.sweep("BS_Gold", brace, P.rect_profile(0.016, 0.016), up=(0, 1, 0), caps=True)
    P.spiral_scroll(B, T(0.19, 0, ZT - 0.075) @ RZ(-90), 0.045, role="BS_Gold", w=0.014, t=0.012, n=9, turns=1.0, ccw=True)
    P.chain(B, T(0.42, 0, za + 0.05), 0.085, "BS_Gold", link=0.028, w=0.011)
    s = 1.25
    zl = za + 0.05 - 0.085 - 0.476 * s
    P.lantern(B, T(0.42, 0, zl), s=s, hang_ring=True, lattice=True)
    B.tag("lamp")
    return B


def build_short():
    B = Builder("PostShort")
    zb = base_stack(B, 0.78)               # footing top ~ 0.26 + pedestal -> ~0.40
    B.tag("shaft")
    zt = zb + 0.17
    B.lathe("BS_Bronze", [(0.060, zb), (0.052, zb + 0.08), (0.048, zt)], seg=8, rot=22.5, bev=0.0)
    for zc, r in ((zb + 0.012, 0.074), (zb + 0.09, 0.062), (zt - 0.012, 0.070)):
        B.lathe("BS_Gold", [(r - 0.028, zc - 0.018), (r, zc - 0.010), (r, zc + 0.010), (r - 0.028, zc + 0.018)], seg=8, rot=22.5)
    # lantern seat: bronze cup + gold ring, then the lantern
    B.lathe("BS_Bronze", [(0.048, zt), (0.090, zt + 0.018), (0.112, zt + 0.045), (0.112, zt + 0.062), (0.0, zt + 0.062)], seg=8,
            rot=22.5, edge_role="BS_Gold")
    B.ring_flat("BS_Gold", 0.118, 0.100, zt + 0.040, 0.014, seg=8, rot=22.5, bev=0.0)
    zlan = zt + 0.062
    P.lantern(B, T(0, 0, zlan), s=0.99, hang_ring=False, lattice=True)
    B.tag("lamp")
    return B


def make(name, builder_fn, focus, size, proxy_pos, extra, out_name):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    P.bs_export.setup_scene_units()
    B = builder_fn()
    B.report()
    ob = B.build(out_name)
    root = bpy.data.objects.new(name, None)
    bpy.context.collection.objects.link(root)
    ob.parent = root
    n = P.tris(ob)
    zmax = max(v.co.z for v in ob.data.vertices)
    xs = [v.co.x for v in ob.data.vertices]
    print("[%s] tris=%d height=%.2f x=[%.2f,%.2f] slots=%s" % (name, n, zmax, min(xs), max(xs), [m.name for m in ob.data.materials]))
    P.save_and_export(name, [root, ob], "ArtSource/Blender/%s.blend" % name,
                      "UnityProject/Assets/_Game/Resources/Models/Props/%s.fbx" % name)
    P.preview_tune()
    P.qc_render(os.path.join(ROOT, "Evidence", "art", name), name, ITER, focus=focus, size=size, proxy_pos=proxy_pos,
                extra=extra)


if ONLY in ("", "tall"):
    make("PRP_LanternPost", build_tall, (0.15, 0, 0.98), 2.35, (-0.95, -0.55),
         [("closeLamp", (1.3, -1.5, 1.35), (0.40, 0, 1.15), 34), ("closeBase", (0.9, -1.1, 0.7), (0, 0, 0.5), 38)], "Post")
if ONLY in ("", "short"):
    make("PRP_LanternPost_Short", build_short, (0, 0, 0.5), 1.4, (-0.7, -0.45),
         [("closeLamp", (0.7, -0.9, 0.85), (0, 0, 0.72), 34)], "PostShort")
