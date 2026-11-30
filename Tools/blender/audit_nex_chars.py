"""Audit of a rigged character file: hierarchy, bones, skinning and animation takes.

Runs in BACKGROUND mode (no window, no context trouble):
    blender -b <file.blend> --python Tools/blender/audit_nex_chars.py -- <output_dir>
Writes <output_dir>/<file>.json and prints one summary line per object and action. Reads only: the file is not
saved and nothing is exported. Written for the NEX character pack (资产库/BeyondSight_AssetPack_v02/91_blend).
"""
import json
import os
import sys

import bpy


def audit():
    data = {"file": bpy.data.filepath, "fps": bpy.context.scene.render.fps, "objects": [], "actions": []}
    for ob in bpy.data.objects:
        e = {
            "name": ob.name, "type": ob.type,
            "parent": ob.parent.name if ob.parent else None, "parent_type": ob.parent_type,
            "loc": [round(v, 3) for v in ob.location], "rot": [round(v, 3) for v in ob.rotation_euler],
            "scale": [round(v, 3) for v in ob.scale], "dims": [round(v, 3) for v in ob.dimensions],
        }
        if ob.type == "MESH":
            e["verts"] = len(ob.data.vertices)
            e["polys"] = len(ob.data.polygons)
            e["materials"] = [m.name if m else None for m in ob.data.materials]
            e["modifiers"] = [m.type for m in ob.modifiers]
            e["vertex_groups"] = len(ob.vertex_groups)
            e["shape_keys"] = ob.data.shape_keys is not None
        if ob.type == "ARMATURE":
            bones = ob.data.bones
            e["bones"] = len(bones)
            e["bone_parent"] = {b.name: (b.parent.name if b.parent else None) for b in bones}
            e["bone_head"] = {b.name: [round(c, 3) for c in (ob.matrix_world @ b.head_local)] for b in bones}
        data["objects"].append(e)
    for act in bpy.data.actions:
        try:
            curves = list(act.fcurves)
        except Exception as ex:  # layered actions without the legacy curve list
            data["actions"].append({"name": act.name, "error": str(ex)})
            continue
        loc = {}
        for f in curves:
            if f.data_path.endswith("location"):
                v = [kp.co[1] for kp in f.keyframe_points]
                loc[f.data_path + "[" + str(f.array_index) + "]"] = [round(min(v), 4), round(max(v), 4), len(v)]
        data["actions"].append({
            "name": act.name,
            "frames": [round(act.frame_range[0], 1), round(act.frame_range[1], 1)],
            "fcurves": len(curves),
            # How far the root moves inside the take: in-place cycles need none.
            "location_channels": loc,
            "markers": [[m.name, m.frame] for m in act.pose_markers],
        })
    return data


def main():
    out_dir = sys.argv[sys.argv.index("--") + 1]
    os.makedirs(out_dir, exist_ok=True)
    data = audit()
    name = os.path.splitext(os.path.basename(bpy.data.filepath))[0]
    with open(os.path.join(out_dir, name + ".json"), "w", encoding="utf-8") as f:
        json.dump(data, f, ensure_ascii=False, indent=1)
    print("[AUDIT] file=%s fps=%s objects=%d actions=%d" % (name, data["fps"], len(data["objects"]), len(data["actions"])))
    for e in data["objects"]:
        extra = ""
        if e["type"] == "MESH":
            extra = " verts=%d polys=%d vgroups=%d mods=%s mats=%s" % (
                e["verts"], e["polys"], e["vertex_groups"], ",".join(e["modifiers"]), ",".join(str(m) for m in e["materials"]))
        elif e["type"] == "ARMATURE":
            extra = " bones=%d" % e["bones"]
        print("  %-22s %-9s parent=%-18s dims=%s%s" % (e["name"], e["type"], e["parent"], e["dims"], extra))
    for a in data["actions"]:
        if "error" in a:
            print("  action %-14s ERROR %s" % (a["name"], a["error"]))
            continue
        moving = {k: v for k, v in a["location_channels"].items() if v[1] - v[0] > 0.02}
        print("  action %-14s frames=%s fcurves=%d moving_location_channels=%s markers=%s" % (
            a["name"], a["frames"], a["fcurves"], json.dumps(moving), a["markers"]))


if __name__ == "__main__":
    main()
