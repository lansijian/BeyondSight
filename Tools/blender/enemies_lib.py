"""Shared helpers for the enemy rig pipeline (enemies_audit / enemies_build / enemies_metrics / enemies_qc).

Own file: does not modify bs_*.py. Run inside Blender (BS_ROOT = repo root, UTF-8 everywhere).
Conventions (Docs/ART_CONVENTIONS.md): 1 unit = 1 m, Z up, character front = Blender -Y, feet at Z=0.
"""
import json
import math
import os
import sys

import bpy
import numpy as np
from mathutils import Matrix, Quaternion, Vector

ROOT = os.environ["BS_ROOT"]
TOOLS = os.path.join(ROOT, "Tools", "blender")
if TOOLS not in sys.path:
    sys.path.insert(0, TOOLS)
import bs_export  # noqa: E402
import bs_materials as bmat  # noqa: E402
import bs_model as M  # noqa: E402
import bs_render  # noqa: E402
import bs_uv  # noqa: E402

SRC_DIR = os.path.join(ROOT, "ThirdParty", "Quaternius_Mech", "Textured", "Blends")
EVID = os.path.join(ROOT, "Evidence", "art", "Enemies")
MANI = os.path.join(ROOT, "AssetManifest")
ART = os.path.join(ROOT, "ArtSource", "Blender", "Enemies")
FBXDIR = os.path.join(ROOT, "UnityProject", "Assets", "_Game", "Resources", "Models", "Enemies")

# role -> source rig (decision documented in AssetManifest/enemy_roles.md)
ROLE_SRC = {"Runner": "Stan", "Armored": "Leela", "Spearman": "George", "Boss": "Mike"}
ROLE_HEIGHT = {"Runner": 1.7, "Armored": 2.5, "Spearman": 2.3, "Boss": 7.0}


# ----------------------------------------------------------------------------- scene / rig access
def open_blend(path):
    bpy.ops.wm.open_mainfile(filepath=path)
    return find_rig()


def find_rig():
    arm = next(o for o in bpy.data.objects if o.type == "ARMATURE")
    meshes = [o for o in bpy.data.objects if o.type == "MESH" and o.vertex_groups and o.name.startswith(("BS_QC",)) is False]
    mesh = max(meshes, key=lambda o: len(o.data.vertices))
    return arm, mesh


def fcurves_of(action):
    for layer in action.layers:
        for strip in layer.strips:
            for cb in strip.channelbags:
                for fc in cb.fcurves:
                    yield fc


def set_action(arm, action):
    act = bpy.data.actions[action] if isinstance(action, str) else action
    ad = arm.animation_data or arm.animation_data_create()
    ad.action = act
    if act.slots:
        ad.action_slot = act.slots[0]
    return act


def goto(f):
    sc = bpy.context.scene
    i = int(math.floor(f + 1e-9))
    sc.frame_set(i, subframe=max(0.0, f - i))


def ev_obj(ob):
    return ob.evaluated_get(bpy.context.evaluated_depsgraph_get())


def sample_bones(arm, frames, names):
    """World-space bone positions per frame: {name: (n,3)}. 'Bone' = head, 'Bone:tail' = tail."""
    out = {n: [] for n in names}
    for f in frames:
        goto(f)
        ev = ev_obj(arm)
        mw = ev.matrix_world
        for n in names:
            bn, _, which = n.partition(":")
            pb = ev.pose.bones[bn]
            out[n].append(tuple(mw @ (pb.tail if which == "tail" else pb.head)))
    return {n: np.array(v, dtype=np.float64) for n, v in out.items()}


def mesh_world_coords(mesh):
    ev = ev_obj(mesh)
    me = ev.to_mesh()
    co = np.empty(len(me.vertices) * 3, dtype=np.float32)
    me.vertices.foreach_get("co", co)
    ev.to_mesh_clear()
    co = co.reshape(-1, 3).astype(np.float64)
    m4 = np.array(mesh.matrix_world)
    return co @ m4[:3, :3].T + m4[:3, 3]


def action_range(act):
    a, b = act.frame_range
    return float(a), float(b)


def clip_frames(act):
    a, b = action_range(act)
    n = int(round(b - a))
    return [a + i for i in range(n + 1)]


def tri_count(mesh):
    me = mesh.data
    return int(sum(len(p.vertices) - 2 for p in me.polygons))


# ----------------------------------------------------------------------------- metrics
def longest_cyclic_run(mask):
    n = len(mask)
    if n == 0 or not mask.any():
        return []
    if mask.all():
        return list(range(n))
    best, best_len, cur_start, cur_len = 0, 0, None, 0
    for j in range(2 * n):
        if mask[j % n]:
            if cur_start is None:
                cur_start, cur_len = j, 0
            cur_len += 1
            if cur_len > best_len and cur_len <= n:
                best, best_len = cur_start, cur_len
        else:
            cur_start = None
    return [(best + k) % n for k in range(best_len)]


def foot_metrics(P, fps, n_cycle, fwd_axis=(0.0, -1.0)):
    """P: (n_cycle+1, 3) world positions of ONE foot over a looping cycle (frame n_cycle == frame 0).
    Returns stance fraction, stride, peak height and skate of the planted foot against the best constant
    ground speed (the speed that makes the mean backward foot velocity in stance cancel)."""
    N = n_cycle
    fx, fy = fwd_axis
    fwd = P[:, 0] * fx + P[:, 1] * fy
    lat = P[:, 0] * (-fy) + P[:, 1] * fx
    z = P[:, 2]
    zc = z[:N]
    zmin, zmax = float(zc.min()), float(zc.max())
    rng = zmax - zmin
    tol = 0.006 + 0.03 * rng
    mask = zc <= zmin + tol
    run = longest_cyclic_run(mask)
    k = len(run)
    res = {"peak_height_m": round(rng, 4), "ground_z_m": round(zmin, 4)}
    if k < 2:
        res.update(stance_frames=k, stance_fraction=0.0, note="no ground contact detected")
        return res
    i0 = run[0]

    def at(arr, j):
        return arr[j % N] if (j % N) != 0 or j == 0 else arr[0]

    fwd_u = np.array([fwd[(i0 + j) % N] for j in range(k)])
    lat_u = np.array([lat[(i0 + j) % N] for j in range(k)])
    L = float(fwd_u[0] - fwd_u[-1])  # backward travel in the body frame during stance (>0 for a walker)
    t_st = (k - 1) / fps
    v_imp = L / t_st if t_st > 0 else 0.0
    vf = np.diff(fwd_u) * fps + v_imp
    vl = np.diff(lat_u) * fps
    sk = np.hypot(vf, vl)
    # also stance-vertical wobble (sink/float of the contact point)
    zs = z[[(i0 + j) % N for j in range(k)]]
    res.update(
        stance_frames=int(k),
        stance_fraction=round(k / N, 3),
        stance_start_frame=int(i0),
        stance_travel_m=round(L, 4),
        implied_ground_speed_mps=round(v_imp, 4),
        stride_m=round(v_imp * N / fps, 4),
        foot_excursion_m=round(float(fwd[:N].max() - fwd[:N].min()), 4),
        skate_max_mps=round(float(sk.max()), 4) if len(sk) else 0.0,
        skate_mean_mps=round(float(sk.mean()), 4) if len(sk) else 0.0,
        stance_height_wobble_m=round(float(zs.max() - zs.min()), 4),
    )
    return res


def root_metrics(Pb, fps, height):
    """Pb: (n+1,3) world positions of the root-most body bone over the clip."""
    d = Pb[-1] - Pb[0]
    net_h = float(math.hypot(d[0], d[1]))
    ext = Pb.max(0) - Pb.min(0)
    path_h = float(np.sum(np.hypot(np.diff(Pb[:, 0]), np.diff(Pb[:, 1]))))
    return {
        "body_net_horizontal_m": round(net_h, 4),
        "body_net_forward_m": round(float(-d[1]), 4),
        "body_horizontal_range_m": [round(float(ext[0]), 4), round(float(ext[1]), 4)],
        "body_vertical_range_m": round(float(ext[2]), 4),
        "body_horizontal_path_m": round(path_h, 4),
        "root_translates": bool(net_h > 0.03 * height),
    }


def clip_metrics(arm, mesh, act, height, loco=False, foot_names=("LowerLeg.L:tail", "LowerLeg.R:tail"), body="Body"):
    """Everything the Unity side needs for one clip, evaluated per frame in world space."""
    set_action(arm, act)
    fr = clip_frames(act)
    fps = bpy.context.scene.render.fps / bpy.context.scene.render.fps_base
    n = len(fr) - 1
    names = [body] + list(foot_names)
    S = sample_bones(arm, fr, names)
    out = {
        "fps": fps,
        "frame_range": [fr[0], fr[-1]],
        "key_frames_in_clip": len(fr),
        "loop_frames": n,
        "duration_s": round(n / fps, 4),
    }
    first_last = float(np.abs(S[body][0] - S[body][-1]).max())
    out["first_equals_last_pose_body"] = bool(first_last < 1e-4)
    out.update(root_metrics(S[body], fps, height))
    # mesh ground clearance (lowest evaluated vertex) over the clip
    zs = []
    for f in fr[:: max(1, len(fr) // 12)]:
        goto(f)
        zs.append(float(mesh_world_coords(mesh)[:, 2].min()))
    out["mesh_min_z_m"] = [round(min(zs), 4), round(max(zs), 4)]
    if loco:
        feet = {}
        for nm in foot_names:
            feet[nm] = foot_metrics(S[nm], fps, n)
        out["feet"] = feet
        sm = [f.get("skate_max_mps", 0) for f in feet.values()]
        sa = [f.get("skate_mean_mps", 0) for f in feet.values()]
        out["skate_max_mps"] = round(max(sm), 4)
        out["skate_mean_mps"] = round(float(np.mean(sa)), 4)
        v = [f.get("implied_ground_speed_mps", 0) for f in feet.values()]
        out["implied_ground_speed_mps"] = round(float(np.mean(v)), 4)
        out["stance_fraction"] = round(float(np.mean([f.get("stance_fraction", 0) for f in feet.values()])), 3)
        out["stride_m"] = round(float(np.mean([f.get("stride_m", 0) for f in feet.values()])), 4)
        out["peak_foot_height_m"] = round(max(f.get("peak_height_m", 0) for f in feet.values()), 4)
        sp = out["implied_ground_speed_mps"]
        out["skate_pct_of_ground_speed"] = round(100.0 * out["skate_mean_mps"] / sp, 1) if sp > 1e-6 else None
    return out


# ----------------------------------------------------------------------------- QC rendering
def _eevee():
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_EEVEE"
    try:
        sc.eevee.taa_render_samples = 24
    except Exception:
        pass
    sc.render.image_settings.file_format = "JPEG"
    sc.render.image_settings.quality = 90
    try:
        sc.view_settings.view_transform = "AgX"
    except Exception:
        pass


def ground_plane(size=40.0, tile=0.5):
    if "QC_Ground" in bpy.data.objects:
        return bpy.data.objects["QC_Ground"]
    bpy.ops.mesh.primitive_plane_add(size=size, location=(0, 0, -0.002))
    g = bpy.context.active_object
    g.name = "QC_Ground"
    m = bpy.data.materials.new("QC_GroundMat")
    m.use_nodes = True
    nt = m.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    bs = nt.nodes.new("ShaderNodeBsdfPrincipled")
    ck = nt.nodes.new("ShaderNodeTexChecker")
    tc = nt.nodes.new("ShaderNodeTexCoord")
    mp = nt.nodes.new("ShaderNodeMapping")
    mp.inputs["Scale"].default_value = (size / tile / 2.0 * 0 + 1.0 / tile * 0.5 * size / size * 2, 1.0 / tile * 0.5 * 2, 1)
    # plane UV spans 0..1 over `size` metres -> checks of `tile` metres
    k = size / tile
    mp.inputs["Scale"].default_value = (k, k, 1)
    ck.inputs["Color1"].default_value = (0.42, 0.40, 0.36, 1)
    ck.inputs["Color2"].default_value = (0.30, 0.29, 0.27, 1)
    nt.links.new(tc.outputs["UV"], mp.inputs["Vector"])
    nt.links.new(mp.outputs["Vector"], ck.inputs["Vector"])
    nt.links.new(ck.outputs["Color"], bs.inputs["Base Color"])
    bs.inputs["Roughness"].default_value = 0.9
    nt.links.new(bs.outputs["BSDF"], out.inputs["Surface"])
    g.data.materials.append(m)
    return g


def add_proxy(loc=(0.0, 1.6, 0.0), height=1.8):
    """Human-scale red proxy (capsule body + head). `loc` is the foot point."""
    if "QC_Human" in bpy.data.objects:
        o = bpy.data.objects["QC_Human"]
        o.location = loc
        return o
    m = bpy.data.materials.new("QC_Red")
    m.use_nodes = True
    b = m.node_tree.nodes.get("Principled BSDF")
    b.inputs["Base Color"].default_value = (0.85, 0.08, 0.05, 1)
    b.inputs["Roughness"].default_value = 0.6
    body_h = height - 0.30
    bpy.ops.mesh.primitive_cylinder_add(radius=0.22, depth=body_h, location=(loc[0], loc[1], loc[2] + body_h / 2))
    a = bpy.context.active_object
    a.name = "QC_Human"
    bpy.ops.mesh.primitive_uv_sphere_add(radius=0.12, location=(loc[0], loc[1], loc[2] + height - 0.14))
    h = bpy.context.active_object
    h.name = "QC_HumanHead"
    for o in (a, h):
        o.data.materials.append(m)
    h.parent = a
    h.matrix_parent_inverse = a.matrix_world.inverted()
    return a


def _camera(loc, target, fov_deg=26.0, name="QC_Cam"):
    if name in bpy.data.objects:
        o = bpy.data.objects[name]
    else:
        o = bpy.data.objects.new(name, bpy.data.cameras.new(name))
        bpy.context.collection.objects.link(o)
    o.data.angle = math.radians(fov_deg)
    o.data.clip_end = 400.0
    o.location = loc
    o.rotation_euler = (Vector(target) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
    bpy.context.scene.camera = o
    return o


def qc_setup(sky=None):
    _eevee()
    bs_render._world()
    bs_render._sun()


def render_to(path, res):
    sc = bpy.context.scene
    sc.render.resolution_x, sc.render.resolution_y = res
    sc.render.resolution_percentage = 100
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
    return path


def stitch(paths, out, cols, pad=0):
    """Tile images (list) into a grid with `cols` columns using Blender image buffers (no PIL needed)."""
    imgs = []
    for p in paths:
        im = bpy.data.images.load(p, check_existing=False)
        w, h = im.size
        a = np.empty(w * h * 4, dtype=np.float32)
        im.pixels.foreach_get(a)
        imgs.append(a.reshape(h, w, 4))
        bpy.data.images.remove(im)
    rows = [imgs[i:i + cols] for i in range(0, len(imgs), cols)]
    row_imgs = []
    for r in rows:
        hh = max(i.shape[0] for i in r)
        parts = []
        for i in r:
            if i.shape[0] < hh:
                i = np.concatenate([i, np.zeros((hh - i.shape[0], i.shape[1], 4), np.float32)], 0)
            parts.append(i)
        row_imgs.append(np.concatenate(parts, 1))
    ww = max(i.shape[1] for i in row_imgs)
    fixed = []
    for i in row_imgs:
        if i.shape[1] < ww:
            i = np.concatenate([i, np.zeros((i.shape[0], ww - i.shape[1], 4), np.float32)], 1)
        fixed.append(i)
    big = np.concatenate(fixed[::-1], 0)  # Blender images are bottom-up
    big = np.ascontiguousarray(big)
    h, w = big.shape[:2]
    im = bpy.data.images.new("stitch_tmp", w, h, alpha=False)
    im.pixels.foreach_set(big.ravel())
    im.filepath_raw = out
    im.file_format = "JPEG"
    sc = bpy.context.scene
    sc.view_settings.view_transform = "Standard"
    im.save(quality=90)
    bpy.data.images.remove(im)
    os.makedirs(os.path.dirname(out), exist_ok=True)
    return out


def write_json(path, data):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8") as f:
        json.dump(data, f, ensure_ascii=False, indent=2)
    print("[JSON]", path)


# ----------------------------------------------------------------------------- strips (QC / exploration)
def ortho_cam(center, scale, view="side", dist=60.0, name="QC_OrthoCam"):
    if name in bpy.data.objects:
        o = bpy.data.objects[name]
    else:
        o = bpy.data.objects.new(name, bpy.data.cameras.new(name))
        bpy.context.collection.objects.link(o)
    o.data.type = "ORTHO"
    o.data.ortho_scale = scale
    o.data.clip_end = 300.0
    c = Vector(center)
    d = {"side": Vector((1, 0, 0)), "front": Vector((0, -1, 0)), "top": Vector((0, 0, 1))}[view]
    o.location = c + d * dist
    o.rotation_euler = (c - o.location).to_track_quat("-Z", "Y" if view != "top" else "Y").to_euler()
    if view == "top":
        o.rotation_euler = (0, 0, 0)
    bpy.context.scene.camera = o
    return o


def render_frames(arm, action, frames, out_dir, tag, view="side", center=None, scale=3.0, res=(360, 480), show=None,
                  travel=None, transparent=False):
    """Render `frames` of `action` with a static ortho camera. travel(frame)->Vector moves the armature (and nothing else)."""
    os.makedirs(out_dir, exist_ok=True)
    set_action(arm, action)
    qc_setup()
    ortho_cam(center or (0, 0, scale * 0.45), scale, view)
    bpy.context.scene.render.film_transparent = transparent
    paths = []
    for f in frames:
        goto(f)
        if travel:
            arm.location = travel(f)
            bpy.context.view_layer.update()
        p = os.path.join(out_dir, "%s_%s_%03d.png" % (tag, view, int(round(f))))
        bpy.context.scene.render.image_settings.file_format = "PNG"
        render_to(p, res)
        paths.append(p)
    if travel:
        arm.location = (0, 0, 0)
    bpy.context.scene.render.image_settings.file_format = "JPEG"
    return paths


def pil_stitch(paths, out, cols, scale=1.0, label=None):
    """Stitch PNG/JPG with system python (PIL). Safe to call from inside Blender."""
    import subprocess
    code = (
        "import sys;from PIL import Image,ImageDraw;"
        "out=sys.argv[1];cols=int(sys.argv[2]);sc=float(sys.argv[3]);ps=sys.argv[4:];"
        "ims=[Image.open(p).convert('RGB') for p in ps];W,H=ims[0].size;W=int(W*sc);H=int(H*sc);"
        "rows=(len(ims)+cols-1)//cols;S=Image.new('RGB',(W*cols,H*rows),(30,30,30));"
        "[S.paste(i.resize((W,H)),((k%cols)*W,(k//cols)*H)) for k,i in enumerate(ims)];"
        "S.save(out,quality=90)"
    )
    os.makedirs(os.path.dirname(out), exist_ok=True)
    subprocess.run([r"D:\miniconda\python.exe", "-c", code, out, str(cols), str(scale)] + list(paths), check=True)
    return out