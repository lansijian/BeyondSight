"""UV helpers. Rule: UV0 is in METRES (1 UV unit = 1 m of surface) so tiling materials keep a fixed texel density.

    bs_uv.box_uv_metres(obj)      # call AFTER applying scale/rotation, per object, before export

Each face is projected along its dominant world axis. Good for stone, floors, walls, rock. Curved sweeps
will show projection seams at 45 degrees; hide them with bevel edges or break into separate objects.
"""
import bmesh
import bpy


def box_uv_metres(obj, origin=(0.0, 0.0, 0.0)):
    me = obj.data
    bm = bmesh.new()
    bm.from_mesh(me)
    uvl = bm.loops.layers.uv.verify()
    mw = obj.matrix_world
    nm = mw.to_3x3()
    ox, oy, oz = origin
    for f in bm.faces:
        n = (nm @ f.normal).normalized()
        ax = max(range(3), key=lambda i: abs(n[i]))
        for l in f.loops:
            p = mw @ l.vert.co
            if ax == 2:
                uv = (p.x - ox, p.y - oy)
            elif ax == 0:
                uv = (p.y - oy, p.z - oz)
            else:
                uv = (p.x - ox, p.z - oz)
            l[uvl].uv = uv
    bm.to_mesh(me)
    bm.free()
    me.update()


def apply_transforms(obj):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
