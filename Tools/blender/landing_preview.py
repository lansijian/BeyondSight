"""Close preview of the stair landings with their lanterns (2026-11-26).

The whole-environment QC (env_qc_scene.py) shows a landing as a few dozen pixels, which is not enough to judge a
ledge 2 m wide and a post on it. This loads the four ENV_* modules, stands the tall lantern post (PRP_LanternPost)
on every anchor ENV_Islands carries (LandingLantern_*, env_islands.build_landing) and a 1.7 m figure on the landing
for scale, and renders each landing close up plus the Player's camera.

A Blender render is only a preview of the sources: no Unity, no fog, no grading, no sky. Art is judged in the Player.

Read-only towards the sources: nothing is saved. Evidence is write-once: a new pass names a new folder.
Run: D:\\blender\\blender.exe -b --factory-startup --python-exit-code 1 --python Tools/blender/landing_preview.py -- <FolderName>
  FolderName  a new folder under Evidence/art/ (it must not hold an image yet)
"""
import math
import os
import sys

ROOT = os.environ.get("BS_ROOT") or os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
os.environ["BS_ROOT"] = ROOT
sys.path.insert(0, os.path.join(ROOT, "Tools", "blender"))

import bpy  # noqa: E402
import bs_export  # noqa: E402
import env_islands as I  # noqa: E402
import env_temple_lib as T  # noqa: E402

# name: (camera position, look target, vertical field of view), Unity world metres
VIEWS = {
    "L_outer": ((-23.0, 9.5, -13.0), (-13.2, 3.6, -2.2), 46.0),   # left stair, landing, from outside the island
    "L_plaza": ((-2.5, 9.0, -10.5), (-12.2, 3.6, -1.6), 46.0),    # the same landing from the plaza side
    "M": ((8.5, 9.5, -9.5), (1.4, 4.2, 2.2), 46.0),               # middle stair, landing, with the slot terraces
    "R_plaza": ((5.0, 9.5, -12.5), (12.6, 3.6, -3.0), 46.0),      # right stair from the plaza side
    "game": ((0.0, 28.0, -40.0), (0.0, 2.0, 1.6), 46.0),          # the Player's default camera (BootEntry.Pose)
}


def load_module(mod):
    """Objects of one ENV_*.blend, linked into the current scene (as env_qc_scene.py does)."""
    with bpy.data.libraries.load(os.path.join(T.BLEND_DIR, mod + ".blend"), link=False) as (src, dst):
        dst.objects = [n for n in src.objects if not n.startswith("QC_")]
    out = [ob for ob in dst.objects if ob is not None]
    for ob in out:
        bpy.context.scene.collection.objects.link(ob)
    return out


def figure(name, p_u):
    """A plain 1.7 m figure (Blender coordinates from Unity) to read sizes against."""
    bpy.ops.mesh.primitive_cylinder_add(radius=0.22, depth=1.45, location=(p_u[0], p_u[1], p_u[2] + 0.725))
    body = bpy.context.active_object
    body.name = name
    bpy.ops.mesh.primitive_uv_sphere_add(radius=0.12, location=(p_u[0], p_u[1], p_u[2] + 1.58))
    head = bpy.context.active_object
    head.name = name + "_head"
    red = bpy.data.materials.new("QC_Figure")
    red.use_nodes = True
    node = next((n for n in red.node_tree.nodes if n.type == "BSDF_PRINCIPLED"), None)
    if node is not None:
        for sock in node.inputs:
            if sock.identifier == "Base Color":
                sock.default_value = (0.85, 0.08, 0.05, 1.0)
    for ob in (body, head):
        ob.data.materials.append(red)


def main():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    if not args:
        raise SystemExit("usage: ... -- <EvidenceFolderName>")
    evid = os.path.join(ROOT, "Evidence", "art", args[0])
    os.makedirs(evid, exist_ok=True)
    if any(f.lower().endswith((".jpg", ".jpeg", ".png")) for f in os.listdir(evid)):
        raise SystemExit("refuse: " + evid + " already holds an image; evidence folders are write-once")

    bpy.ops.wm.read_factory_settings(use_empty=True)
    bs_export.setup_scene_units()
    for mod in ("ENV_Islands", "ENV_Roads", "ENV_Temple", "ENV_Far"):
        load_module(mod)
    with bpy.data.libraries.load(os.path.join(T.BLEND_DIR, "PRP_LanternPost.blend"), link=False) as (src, dst):
        dst.objects = [n for n in src.objects if not n.startswith("BS_QC_")]
    posts = [ob for ob in dst.objects if ob is not None and ob.type == "MESH"]
    if not posts:
        raise SystemExit("no mesh in PRP_LanternPost.blend")

    # A post on every anchor, its arm along the lane (the post's arm lies along its local +X in the source file).
    anchors = sorted([o for o in bpy.context.scene.objects if o.name.startswith("LandingLantern_")], key=lambda o: o.name)
    placed = []
    for k, a in enumerate(anchors):
        lname, tag = a.name.split("_")[1], a.name.split("_")[2]
        seg = I.landings(I.J["lanes"][lname])[0]
        s = (seg["s0_m"] + seg["s1_m"]) / 2.0 + (I.LANDING["mid_shift"] if lname == "M" else 0.0)
        _p, t = I.lane_frame(I.J["lanes"][lname], s)
        post = posts[0] if k == 0 else posts[0].copy()          # later posts share the mesh
        # Objects that arrive through libraries.load belong to no collection: every one of them has to be linked,
        # the first included (the first pass of this preview left the first post out of the render).
        bpy.context.scene.collection.objects.link(post)
        post.location = a.location
        post.rotation_euler = (0.0, 0.0, math.atan2(-t[1], -t[0]))
        placed.append((a.name, a.location[:], math.degrees(post.rotation_euler.z)))
        print("[PREVIEW] %s at (%.2f, %.2f, %.2f) Blender, arm yaw %.1f deg" % (a.name, *a.location, math.degrees(post.rotation_euler.z)))
    # one figure on the landing of each stair, on the road's centre line
    for lname in "LMR":
        seg = I.landings(I.J["lanes"][lname])[0]
        p, _t = I.lane_frame(I.J["lanes"][lname], (seg["s0_m"] + seg["s1_m"]) / 2.0)
        figure("QC_Figure_" + lname, T.B(p))

    # The sidecar is written before the renders: a pass that fails half-way must not leave images without a record.
    with open(os.path.join(evid, "qc.txt"), "w", encoding="utf-8") as f:
        f.write("Stair landing preview. A PREVIEW OF THE SOURCES, NOT GAME EVIDENCE: no Unity, no fog, no grading, "
                "no sky, no HUD.\nposts: %d\n" % len(placed) +
                "".join("%s (%.2f, %.2f, %.2f) arm yaw %.1f\n" % (nm, loc[0], loc[1], loc[2], yaw) for nm, loc, yaw in placed) +
                "cameras: " + "; ".join("%s %s -> %s fov %s" % (k, v[0], v[1], v[2]) for k, v in VIEWS.items()) + "\n")
    T.qc_world(sky=0.9, sun=3.4)
    bpy.context.scene.view_settings.exposure = -1.7
    for name, (loc, aim, fov) in VIEWS.items():
        cam = T.qc_cam("QC_Cam_" + name, loc, aim, fov_v=fov)
        T.qc_render(os.path.join(evid, "landing_%s.jpg" % name), cam, res=(1600, 900))
        print("[RENDER]", os.path.join(evid, "landing_%s.jpg" % name))


if __name__ == "__main__":
    main()
