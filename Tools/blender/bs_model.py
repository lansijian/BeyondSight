"""Shared hard-surface modelling helpers. All dimensions in metres, Z up, front = -Y.

Every primitive gets: transforms applied, a bevel (so edges catch light), box-UV in metres, one BS_* material.
Use `finish(parts, name, origin)` to join parts into one multi-material mesh.
"""
import math
import bmesh
import bpy

import bs_materials as bm_
import bs_uv


def _link(ob):
    bpy.context.collection.objects.link(ob)
    return ob


def _activate(ob):
    bpy.ops.object.select_all(action="DESELECT")
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob


def bevel(ob, width, segments=2, angle=35.0):
    if width <= 0:
        return
    _activate(ob)
    m = ob.modifiers.new("bv", "BEVEL")
    m.width = width
    m.segments = segments
    m.limit_method = "ANGLE"
    m.angle_limit = math.radians(angle)
    bpy.ops.object.modifier_apply(modifier=m.name)


def _finish_part(ob, role, bev, uv=True):
    _activate(ob)
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
    bevel(ob, bev)
    if uv:
        bs_uv.box_uv_metres(ob)
    bm_.assign(ob, role)
    return ob


def cyl(name, r, h, z0, role, verts=16, rot_deg=0.0, bev=0.02, loc_xy=(0, 0), r_top=None):
    """Vertical prism / frustum. verts=8 + rot 22.5 gives an octagon with flats on the axes."""
    bpy.ops.mesh.primitive_cone_add(vertices=verts, radius1=r, radius2=(r if r_top is None else r_top), depth=h,
                                    location=(loc_xy[0], loc_xy[1], z0 + h / 2))
    ob = bpy.context.active_object
    ob.name = name
    ob.rotation_euler = (0, 0, math.radians(rot_deg))
    return _finish_part(ob, role, bev)


def box(name, size, loc, role, rot_deg=(0, 0, 0), bev=0.015):
    bpy.ops.mesh.primitive_cube_add(size=1, location=loc)
    ob = bpy.context.active_object
    ob.name = name
    ob.scale = size
    ob.rotation_euler = tuple(math.radians(a) for a in rot_deg)
    return _finish_part(ob, role, bev)


def sphere(name, r, loc, role, seg=8, rings=5, scale=(1, 1, 1), bev=0.0):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=seg, ring_count=rings, radius=r, location=loc)
    ob = bpy.context.active_object
    ob.name = name
    ob.scale = scale
    return _finish_part(ob, role, bev)


def torus(name, major, minor, loc, role, rot_deg=(0, 0, 0), major_seg=24, minor_seg=6):
    bpy.ops.mesh.primitive_torus_add(major_radius=major, minor_radius=minor, major_segments=major_seg,
                                     minor_segments=minor_seg, location=loc)
    ob = bpy.context.active_object
    ob.name = name
    ob.rotation_euler = tuple(math.radians(a) for a in rot_deg)
    return _finish_part(ob, role, 0.0)


def ring(name, r_out, r_in, h, z0, role, verts=16, rot_deg=0.0, bev=0.012, loc_xy=(0, 0)):
    """Hollow ring (washer) with real thickness."""
    me = bpy.data.meshes.new(name)
    b = bmesh.new()
    rot = math.radians(rot_deg)

    def circ(r, z):
        return [b.verts.new((loc_xy[0] + r * math.cos(rot + 2 * math.pi * i / verts),
                             loc_xy[1] + r * math.sin(rot + 2 * math.pi * i / verts), z)) for i in range(verts)]

    ob_, ot_, ib_, it_ = circ(r_out, z0), circ(r_out, z0 + h), circ(r_in, z0), circ(r_in, z0 + h)
    for i in range(verts):
        j = (i + 1) % verts
        b.faces.new((ob_[i], ob_[j], ot_[j], ot_[i]))
        b.faces.new((it_[j], it_[i], ib_[i], ib_[j]))
        b.faces.new((ot_[i], ot_[j], it_[j], it_[i]))
        b.faces.new((ib_[j], ib_[i], ob_[i], ob_[j]))
    bmesh.ops.recalc_face_normals(b, faces=b.faces)
    b.to_mesh(me)
    b.free()
    ob = _link(bpy.data.objects.new(name, me))
    return _finish_part(ob, role, bev)


def around(prefix, n, radius, fn, start_deg=0.0):
    """Call fn(index, angle_deg, x, y) for n positions on a circle."""
    out = []
    for i in range(n):
        a = start_deg + 360.0 * i / n
        x, y = radius * math.cos(math.radians(a)), radius * math.sin(math.radians(a))
        out.append(fn(i, a, x, y))
    return out


def smooth(ob, angle=38.0):
    _activate(ob)
    try:
        bpy.ops.object.shade_smooth_by_angle(angle=math.radians(angle))
    except Exception:
        try:
            bpy.ops.object.shade_smooth()
        except Exception:
            pass


def finish(parts, name, origin=(0, 0, 0)):
    """Join parts into one object (multi-material), set origin, smooth by angle."""
    parts = [p for p in parts if p is not None]
    bpy.ops.object.select_all(action="DESELECT")
    for p in parts:
        p.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.join()
    ob = bpy.context.active_object
    ob.name = name
    bpy.context.scene.cursor.location = origin
    bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    smooth(ob)
    return ob


def tri_count(ob):
    me = ob.data
    me.calc_loop_triangles()
    return len(me.loop_triangles)
