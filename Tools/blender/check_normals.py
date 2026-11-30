"""Face-orientation QC for the hand-built env meshes. Prints, per mesh object, how many faces of each BS_* role point up/down.
Rules: BS_Stone / BS_Gold TOP faces must point up. Any BS_Stone face pointing down is a winding bug (Unity culls it,
Blender's default viewport/EEVEE does not, so renders hide the problem).

    blender -b <file.blend> --python Tools/blender/check_normals.py
"""
import bpy

bad = 0
for ob in bpy.data.objects:
    if ob.type != "MESH":
        continue
    me = ob.data
    up = {}; down = {}
    for p in me.polygons:
        if not me.materials:
            continue
        m = me.materials[p.material_index].name
        wn = (ob.matrix_world.to_3x3() @ p.normal)
        if wn.z > 0.5:
            up[m] = up.get(m, 0) + 1
        elif wn.z < -0.5:
            down[m] = down.get(m, 0) + 1
    stone_down = down.get("BS_Stone", 0)
    flag = "  <-- BS_Stone faces DOWN" if stone_down else ""
    if stone_down:
        bad += 1
    print("[NORMALS] %-22s up: %s | down: %s%s" % (ob.name, {k: v for k, v in up.items() if k in ('BS_Stone', 'BS_Gold')}, {k: v for k, v in down.items() if k in ('BS_Stone', 'BS_Gold')}, flag))
print("[NORMALS] objects with BS_Stone facing down:", bad)
