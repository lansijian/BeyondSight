"""Self-test of the shared Blender helpers: stone plinth + bronze post + gold cap + jade glow, rendered with real textures."""
import os, sys
sys.path.insert(0, os.path.join(os.environ["BS_ROOT"], "Tools", "blender"))
import bpy
import bs_materials as bm, bs_uv, bs_render

bpy.ops.wm.read_factory_settings(use_empty=True)

def prim(kind, loc, scale, role, **kw):
    getattr(bpy.ops.mesh, "primitive_%s_add" % kind)(location=loc, **kw)
    o = bpy.context.active_object
    o.scale = scale
    bs_uv.apply_transforms(o)
    bm.assign(o, role)
    bs_uv.box_uv_metres(o)
    return o

prim("cube", (0, 0, -0.1), (4, 4, 0.1), "BS_Stone", size=2)
prim("cube", (0, 0, 0.3), (1.2, 1.2, 0.3), "BS_StoneTrim", size=2)
prim("cylinder", (0, 0, 1.4), (0.25, 0.25, 0.8), "BS_Bronze", radius=1, depth=2)
prim("cylinder", (0, 0, 2.3), (0.32, 0.32, 0.06), "BS_Gold", radius=1, depth=2)
prim("uv_sphere", (0, 0, 2.55), (0.18, 0.18, 0.18), "BS_JadeGlow", radius=1)
prim("cube", (-3.2, 0, 0.8), (0.9, 2.5, 0.8), "BS_StoneBase", size=2)
prim("cube", (3.2, 0, 0.8), (0.9, 2.5, 0.8), "BS_Rock", size=2)
out = os.path.join(os.environ["BS_ROOT"], "Evidence", "art", "_selftest")
bs_render.render_views(out, "selftest", focus=(0, 0, 1.2), size=5.0, views=("hero34",), engine=os.environ.get("BS_ENGINE", "BLENDER_EEVEE"))
print("SELFTEST_OK", bm.all_roles())
