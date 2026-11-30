"""Axis/scale marker model: 1 m wide (X), 0.5 m deep (Y), 2 m tall (Z). Red nose on Blender -Y (FRONT), blue arrow on +X (right)."""
import bpy, os, sys
sys.path.insert(0, os.path.join(os.environ["BS_ROOT"], "Tools", "blender"))
import bs_export

bpy.ops.wm.read_factory_settings(use_empty=True)
bs_export.setup_scene_units()

def box(name, size, loc, color):
    bpy.ops.mesh.primitive_cube_add(size=1, location=loc)
    o = bpy.context.active_object
    o.name = name
    o.scale = size
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    m = bpy.data.materials.new("M_" + name); m.diffuse_color = color
    o.data.materials.append(m)
    return o

body = box("Body", (1.0, 0.5, 2.0), (0, 0, 1.0), (0.7, 0.7, 0.7, 1))
nose = box("NoseFront", (0.2, 0.3, 0.2), (0, -0.4, 1.5), (1, 0, 0, 1))      # Blender -Y = front
right = box("MarkerRight", (0.4, 0.1, 0.1), (0.7, 0, 1.0), (0, 0, 1, 1))     # Blender +X
out = os.path.join(os.environ["BS_ROOT"], "UnityProject", "Assets", "_Game", "Resources", "Models", "_test", "AxisMarker.fbx")
bs_export.export_fbx(out)
