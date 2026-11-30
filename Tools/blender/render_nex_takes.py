"""Contact sheet of every animation take in a rigged character file, rendered in BACKGROUND mode.

    blender -b <file.blend> --python Tools/blender/render_nex_takes.py -- <output_dir> [frames_per_take]

For each action: one row of stills spread over the take, from a front three-quarter view, with the file's own
studio lights. Rows are stacked into <output_dir>/takes_<file>.jpg (needs Pillow in the Python that runs outside
Blender: Tools/py/nex_takes_sheet.py). Prints, per action, the frame range, curve count and how far the root
moves inside the take (in-place cycles need none). Reads only: the file is not saved and nothing is exported.
Blender 4.4+/5.x stores curves per action slot (layer -> strip -> channelbag), not in action.fcurves.
"""
import math
import os
import sys

import bpy
from mathutils import Vector


def curves_of(act):
    out = []
    for layer in act.layers:
        for strip in layer.strips:
            bags = getattr(strip, "channelbags", None)
            for bag in bags:
                out.extend(bag.fcurves)
    return out


def make_camera(target):
    cam_data = bpy.data.cameras.new("AuditCam")
    cam_data.lens = 50.0
    cam = bpy.data.objects.new("AuditCam", cam_data)
    bpy.context.collection.objects.link(cam)
    cam.location = Vector((3.2, -4.2, 1.9))
    d = target - cam.location
    cam.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()
    bpy.context.scene.camera = cam
    return cam


def main():
    args = sys.argv[sys.argv.index("--") + 1:]
    out_dir = args[0]
    per_take = int(args[1]) if len(args) > 1 else 6
    os.makedirs(out_dir, exist_ok=True)
    name = os.path.splitext(os.path.basename(bpy.data.filepath))[0]
    rig = next(ob for ob in bpy.data.objects if ob.type == "ARMATURE")
    mesh = next(ob for ob in bpy.data.objects if ob.type == "MESH" and ob.parent == rig)
    top = max((mesh.matrix_world @ Vector(c)).z for c in mesh.bound_box)
    make_camera(Vector((0.0, 0.0, top * 0.52)))
    sc = bpy.context.scene
    sc.render.engine = os.environ.get("BS_ENGINE", "BLENDER_EEVEE")
    sc.render.resolution_x = sc.render.resolution_y = 400
    sc.render.resolution_percentage = 100
    sc.render.image_settings.file_format = "PNG"
    try:
        sc.eevee.taa_render_samples = 16
    except Exception:
        pass
    if rig.animation_data is None:
        rig.animation_data_create()
    print("[TAKES] file=%s height=%.2f" % (name, top), flush=True)
    for act in sorted(bpy.data.actions, key=lambda a: a.name):
        curves = curves_of(act)
        rig.animation_data.action = act
        if len(act.slots):
            rig.animation_data.action_slot = act.slots[0]
        a, b = act.frame_range
        root = {}
        for fc in curves:
            if fc.data_path.endswith("location"):
                v = [kp.co[1] for kp in fc.keyframe_points]
                if max(v) - min(v) > 0.02:
                    root[fc.data_path + "[%d]" % fc.array_index] = [round(min(v), 3), round(max(v), 3)]
        keys = sum(len(fc.keyframe_points) for fc in curves)
        print("  action %-14s frames=%.1f-%.1f (%.2fs) fcurves=%d keys=%d moving_root=%s" % (
            act.name, a, b, (b - a) / sc.render.fps, len(curves), keys, root), flush=True)
        frames = [a + (b - a) * i / (per_take - 1) for i in range(per_take)] if per_take > 1 else [a]
        for i, f in enumerate(frames):
            sc.frame_set(int(round(f)), subframe=f - int(f))
            sc.render.filepath = os.path.join(out_dir, "f_%s_%s_%02d.png" % (name, act.name, i))
            bpy.ops.render.render(write_still=True)
    print("[TAKES] done", flush=True)


if __name__ == "__main__":
    main()
