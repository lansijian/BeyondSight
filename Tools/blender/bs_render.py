"""Preview renderer for QC. Renders the CURRENT scene from named cameras with a human-scale proxy.

    import bs_render
    bs_render.render_views(out_dir, "TWR_Bolt", focus=(0, 0, 2.2), size=7.0, views=("hero34","front","top"))

Output: <out_dir>/<name>_<view>.jpg  (1280x720). Uses the real ambientCG textures via bs_materials.
A 1.8 m red proxy stands 2 m from the origin so scale is always visible. Remove it with proxy=False.
"""
import math
import os
import bpy
from mathutils import Vector


def _world(strength=float(os.environ.get("BS_SKY","0.18")), sun_elev_deg=42.0, sun_rot_deg=-35.0):
    """Blender 5 physical sky (MULTIPLE_SCATTERING) (no sun disc; the SUN light carries the sun). Gives metals a horizon and sky to reflect."""
    w = bpy.data.worlds.new("BS_QC_World") if "BS_QC_World" not in bpy.data.worlds else bpy.data.worlds["BS_QC_World"]
    w.use_nodes = True
    nt = w.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputWorld")
    bg = nt.nodes.new("ShaderNodeBackground")
    sky = nt.nodes.new("ShaderNodeTexSky")
    sky.sky_type = "MULTIPLE_SCATTERING"
    sky.sun_disc = False
    sky.sun_elevation = math.radians(sun_elev_deg)
    sky.sun_rotation = math.radians(sun_rot_deg)
    sky.altitude = 3000.0          # high altitude = clearer, bluer, lighter sky
    sky.air_density = 1.0
    nt.links.new(sky.outputs["Color"], bg.inputs["Color"])
    bg.inputs["Strength"].default_value = strength
    nt.links.new(bg.outputs["Background"], out.inputs["Surface"])
    bpy.context.scene.world = w


def _sun(energy=float(os.environ.get("BS_SUN","2.6")), elev_deg=42.0, rot_deg=-35.0):
    """SUN light aimed so it matches the sky's sun position (light travels from the sun toward the origin)."""
    if "BS_QC_Sun" in bpy.data.objects:
        return
    d = bpy.data.lights.new("BS_QC_Sun", "SUN")
    d.energy = energy
    d.angle = math.radians(1.5)
    o = bpy.data.objects.new("BS_QC_Sun", d)
    bpy.context.collection.objects.link(o)
    o.rotation_euler = (math.radians(90.0 - elev_deg), 0, math.radians(rot_deg))


def _proxy():
    if "BS_QC_Human" in bpy.data.objects:
        return
    m = bpy.data.materials.new("BS_QC_Red")
    m.use_nodes = True
    # By node type and socket identifier, not by name: names follow the interface language, and looking for
    # "Principled BSDF" returned None on a localised Blender 5.3 (2026-11-25).
    b = next((n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED"), None)
    if b is not None:
        for sock in b.inputs:
            if sock.identifier == "Base Color":
                sock.default_value = (0.85, 0.08, 0.05, 1)
            elif sock.identifier == "Roughness":
                sock.default_value = 0.6
    bpy.ops.mesh.primitive_cylinder_add(radius=0.25, depth=1.45, location=(2.0, -2.0, 0.725))
    a = bpy.context.active_object; a.name = "BS_QC_Human"
    bpy.ops.mesh.primitive_uv_sphere_add(radius=0.14, location=(2.0, -2.0, 1.66))
    b = bpy.context.active_object; b.name = "BS_QC_Head"
    for o in (a, b):
        o.data.materials.append(m)


def _cam(name, loc, target, fov_deg):
    if name in bpy.data.objects:
        o = bpy.data.objects[name]
    else:
        cd = bpy.data.cameras.new(name)
        o = bpy.data.objects.new(name, cd)
        bpy.context.collection.objects.link(o)
    o.data.angle = math.radians(fov_deg)
    o.location = loc
    d = Vector(target) - Vector(loc)
    o.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()
    return o


def render_views(out_dir, name, focus=(0, 0, 1.5), size=6.0, views=("hero34", "front", "top"),
                 engine="BLENDER_EEVEE", samples=32, res=(1280, 720), proxy=True):
    os.makedirs(out_dir, exist_ok=True)
    sc = bpy.context.scene
    _world()
    _sun()
    if proxy:
        _proxy()
    sc.render.engine = engine
    if engine == "CYCLES":
        sc.cycles.samples = samples
        sc.cycles.device = "CPU"
    else:
        try:
            sc.eevee.taa_render_samples = samples
        except Exception:
            pass
    sc.render.resolution_x, sc.render.resolution_y = res
    sc.render.image_settings.file_format = "JPEG"
    sc.render.image_settings.quality = 90
    try:
        sc.view_settings.view_transform = "AgX"
    except Exception:
        pass
    f = Vector(focus)
    dist = size * 2.1
    poses = {
        "hero34": (f + Vector((dist * 0.62, -dist * 0.78, dist * 0.55)), 38),
        "front": (f + Vector((0, -dist * 1.15, size * 0.15)), 34),
        "side": (f + Vector((dist * 1.15, 0, size * 0.15)), 34),
        "top": (f + Vector((0.01, -0.01, dist * 1.25)), 34),
        "low": (f + Vector((dist * 0.55, -dist * 0.8, -size * 0.15)), 40),
    }
    paths = []
    for v in views:
        loc, fov = poses[v]
        sc.camera = _cam("BS_QC_Cam_" + v, loc, f, fov)
        p = os.path.join(out_dir, "%s_%s.jpg" % (name, v))
        sc.render.filepath = p
        bpy.ops.render.render(write_still=True)
        paths.append(p)
        print("[RENDER]", p)
    return paths
