"""Audit the four Quaternius rigs BEFORE any change. Units here are the source file's own units ("raw").

  set BS_ROOT=<repo>; blender -b --factory-startup --python Tools/blender/enemies_audit.py

Out: AssetManifest/enemy_audit.json, Evidence/art/Enemies/audit_<Rig>_{hero34,front,side}.jpg (+ audit_contact.jpg).
Answers: why Blender reports dims such as 4.16 x 2.83 x 6.09 (George), real standing height, forward axis,
object scale/rotation, root motion in 'Body' / foot IK roots, tri counts, bones, per-action frame ranges.
"""
import os
import subprocess
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy
import numpy as np
from mathutils import Vector

import enemies_lib as L

RIGS = ["George", "Leela", "Mike", "Stan"]
KEY_ACTIONS = ["Idle", "Walk", "Run", "HitRecieve_1", "HitRecieve_2", "Death", "Punch", "Kick", "Shoot", "SwordSlash"]


def bbox(co):
    mn, mx = co.min(0), co.max(0)
    return {"min": [round(float(x), 3) for x in mn], "max": [round(float(x), 3) for x in mx],
            "dims": [round(float(x), 3) for x in (mx - mn)]}


def audit_rig(name):
    arm, mesh = L.open_blend(os.path.join(L.SRC_DIR, name + ".blend"))
    sc = bpy.context.scene
    d = {"rig": name, "scene_fps": sc.render.fps / sc.render.fps_base, "scene_frame_range": [sc.frame_start, sc.frame_end],
         "scene_unit_scale": sc.unit_settings.scale_length}
    d["objects"] = []
    for o in bpy.data.objects:
        e = {"name": o.name, "type": o.type, "location": [round(x, 4) for x in o.location],
             "rotation_euler_deg": [round(float(np.degrees(x)), 3) for x in o.rotation_euler],
             "scale": [round(x, 4) for x in o.scale], "dimensions_blender": [round(x, 3) for x in o.dimensions],
             "parent": o.parent.name if o.parent else None,
             "parent_inverse_is_identity": bool(np.allclose(np.array(o.matrix_parent_inverse), np.eye(4), atol=1e-6))}
        if o.type == "MESH":
            e["modifiers"] = [m.type + ":" + m.name for m in o.modifiers]
            e["vertex_groups"] = len(o.vertex_groups)
        d["objects"].append(e)
    d["mesh"] = {"name": mesh.name, "verts": len(mesh.data.vertices), "polys": len(mesh.data.polygons),
                 "tris": L.tri_count(mesh), "uv_layers": [u.name for u in mesh.data.uv_layers],
                 "materials": [m.name for m in mesh.data.materials if m], "texture": [i.name for i in bpy.data.images if i.size[0] > 0]}
    # --- why do the dims look odd?  Compare REST pose, Idle f0, and the pose saved in the file.
    cur_act = arm.animation_data.action.name if arm.animation_data and arm.animation_data.action else None
    cur_frame = sc.frame_current
    d["file_state"] = {"active_action": cur_act, "frame_current": cur_frame, "blender_dims_of_mesh": [round(x, 3) for x in mesh.dimensions]}
    arm.data.pose_position = "REST"
    bpy.context.view_layer.update()
    d["bbox_rest_pose"] = bbox(L.mesh_world_coords(mesh))
    arm.data.pose_position = "POSE"
    L.set_action(arm, "Idle")
    L.goto(0)
    co = L.mesh_world_coords(mesh)
    d["bbox_idle_f0"] = bbox(co)
    L.goto(sc.frame_current if cur_frame else 1)
    d["bbox_idle_at_file_frame"] = bbox(L.mesh_world_coords(mesh))
    d["standing_height_raw"] = round(float(co[:, 2].max() - co[:, 2].min()), 3)
    d["feet_min_z_idle_raw"] = round(float(co[:, 2].min()), 3)
    # head-top excluding thin antennas (George): height where 98th percentile of verts lies
    d["height_p99_raw"] = round(float(np.percentile(co[:, 2], 99.5) - co[:, 2].min()), 3)
    # forward axis: toes of the foot bones point where?
    fw = []
    for b in arm.data.bones:
        if b.name.startswith("Foot.") and not b.name.startswith("FootBack"):
            v = Vector(b.tail_local) - Vector(b.head_local)
            fw.append([round(x, 3) for x in v.normalized()])
    d["foot_bone_direction_head_to_tail"] = fw
    d["forward_axis_conclusion"] = "-Y" if all(abs(v[1]) > 0.9 and v[1] < 0 for v in fw) else "check"
    # --- bones
    d["bones"] = [{"name": b.name, "parent": b.parent.name if b.parent else None, "deform": b.use_deform,
                   "head": [round(x, 3) for x in b.head_local], "tail": [round(x, 3) for x in b.tail_local]} for b in arm.data.bones]
    d["bone_count"] = len(arm.data.bones)
    d["root_bones"] = [b.name for b in arm.data.bones if b.parent is None]
    d["ik_constraints"] = [{"bone": pb.name, "target": c.subtarget, "chain": c.chain_count, "pole": c.pole_subtarget}
                           for pb in arm.pose.bones for c in pb.constraints if c.type == "IK"]
    # --- actions
    fps = d["scene_fps"]
    d["actions"] = {}
    h = d["standing_height_raw"]
    for act in sorted(bpy.data.actions, key=lambda a: a.name):
        a0, a1 = L.action_range(act)
        e = {"frame_range": [a0, a1], "frames": int(round(a1 - a0)) + 1, "duration_s": round((a1 - a0) / fps, 3)}
        if act.name in KEY_ACTIONS:
            m = L.clip_metrics(arm, mesh, act, h, loco=act.name in ("Walk", "Run"))
            for k in ("root_translates", "body_net_horizontal_m", "body_net_forward_m", "body_horizontal_range_m",
                      "body_vertical_range_m", "first_equals_last_pose_body", "mesh_min_z_m"):
                e[k] = m[k]
            if "feet" in m:
                e["feet_raw_units"] = m["feet"]
                for k in ("stance_fraction", "stride_m", "implied_ground_speed_mps", "skate_max_mps", "skate_mean_mps",
                          "skate_pct_of_ground_speed", "peak_foot_height_m"):
                    e[k.replace("_m", "_raw").replace("_mps", "_raw_per_s")] = m[k]
        d["actions"][act.name] = e
    d["note_units"] = "all distances in this file are SOURCE units (not metres); see enemy_anim_metrics.json for metres"
    return d, arm, mesh


def render_audit(name, arm, mesh):
    L.set_action(arm, "Idle")
    L.goto(0)
    # proxy: 1.8 m human, to scale (shows the raw rig is ~3x a person)
    L.add_proxy(loc=(5.0, -3.0, 0.0), height=1.8)
    L.qc_setup()
    outs = bs_render_views(name)
    return outs


def bs_render_views(name):
    import bs_render
    return bs_render.render_views(L.EVID, "audit_" + name, focus=(0, -0.3, 3.2), size=7.5, views=("hero34", "front", "side"),
                                  proxy=False, res=(800, 800), samples=24)


def main():
    os.makedirs(L.EVID, exist_ok=True)
    out = {}
    rend = []
    for n in RIGS:
        d, arm, mesh = audit_rig(n)
        out[n] = d
        rend += render_audit(n, arm, mesh)
        print("[AUDIT]", n, "height", d["standing_height_raw"], "tris", d["mesh"]["tris"], "bones", d["bone_count"])
    L.write_json(os.path.join(L.MANI, "enemy_audit.json"), out)
    # contact sheet via system python (PIL)
    py = r"D:\miniconda\python.exe"
    code = (
        "import sys;from PIL import Image,ImageDraw;"
        "ps=sys.argv[2:];n=3;W,H=800,800;rows=len(ps)//n;"
        "s=Image.new('RGB',(W*n//2,H*rows//2));"
        "[s.paste(Image.open(p).resize((W//2,H//2)),((i%n)*W//2,(i//n)*H//2)) for i,p in enumerate(ps)];"
        "s.save(sys.argv[1],quality=88)"
    )
    subprocess.run([py, "-c", code, os.path.join(L.EVID, "audit_contact.jpg")] + rend, check=True)
    print("[SHEET]", os.path.join(L.EVID, "audit_contact.jpg"))


main()
