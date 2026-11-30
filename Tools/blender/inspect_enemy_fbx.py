"""Why do the enemy joints throw their meshes when they rotate? Compares the source .blend with the exported FBX.

    blender -b --python-exit-code 1 --python Tools/blender/inspect_enemy_fbx.py -- <CHR_Enemies.blend> <fbx dir> <enemy>

Part 1 reads the .blend as saved. Part 2 imports <enemy>.fbx into a fresh file the way Unity would see it. For
every joint (an Empty with mesh children) it prints where each child mesh's origin sits relative to the joint:
it has to be (0, 0, 0), otherwise the mesh orbits the joint at that offset when the joint turns. Reads only.
"""
import os
import sys

import bpy
from mathutils import Vector


def report(title, root_name):
    root = bpy.data.objects.get(root_name)
    print("[INSPECT] %s: root=%s" % (title, root_name if root else "NOT FOUND"), flush=True)
    if root is None:
        return
    for j in sorted([o for o in root.children_recursive if o.type == "EMPTY"], key=lambda o: o.name):
        meshes = [c for c in j.children if c.type == "MESH"]
        if not meshes:
            print("  %-12s loc=%s (no meshes)" % (j.name[-12:], [round(v, 3) for v in j.location]))
            continue
        offs = []
        for m in meshes:
            # world offset between the mesh origin and its joint, expressed in the joint's frame
            rel = j.matrix_world.inverted() @ m.matrix_world.translation
            verts = [m.matrix_world @ v.co for v in m.data.vertices]
            centre = sum(verts, Vector()) / len(verts)
            far = (centre - j.matrix_world.translation).length
            offs.append("%s originRel=%s centreDist=%.2f" % (m.name.split("_", 1)[-1], [round(v, 3) for v in rel], far))
        print("  %-12s worldLoc=%s rot=%s" % (j.name[-12:], [round(v, 3) for v in j.matrix_world.translation],
                                              [round(v, 3) for v in j.rotation_euler]))
        for o in offs:
            print("      " + o)


def main():
    args = sys.argv[sys.argv.index("--") + 1:]
    blend, fbx_dir, enemy = args[0], args[1], args[2]
    bpy.ops.wm.open_mainfile(filepath=blend)
    report("SOURCE " + blend, enemy)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    path = os.path.join(fbx_dir, enemy + ".fbx")
    bpy.ops.import_scene.fbx(filepath=path)
    print("[INSPECT] imported %s: %d objects, scale factor %.4f" % (
        path, len(bpy.data.objects), bpy.context.scene.unit_settings.scale_length), flush=True)
    tops = [o for o in bpy.data.objects if o.parent is None]
    for t in tops:
        report("FBX " + t.name, t.name)
        for j in sorted([o for o in t.children_recursive if o.type == "EMPTY"], key=lambda o: o.name)[:4]:
            print("  sample joint %s local loc=%s rot=%s scale=%s parent=%s" % (
                j.name, [round(v, 3) for v in j.location], [round(v, 3) for v in j.rotation_euler],
                [round(v, 3) for v in j.scale], j.parent.name if j.parent else None))


if __name__ == "__main__":
    main()
