"""CHR_Boss - 断界将 (enemy id break_general), the Boss at the end of a run.

A machine general in the language of the three minions (model_chr_enemies.py), 2.8 times their height: dark
gunmetal armour, bronze edges, red lacquer plates, a cyan rift core where the heart would be and cyan cracks
running out of it (BS_JadeGlow is reserved for portals, the core and this one model). It carries a halberd.

The silhouette, so it reads at the battle camera (about 110 px tall when it reaches the core):
  a very wide three-tier pair of pauldrons, a tall red crest, a long halberd standing above the head,
  arms that reach below the hips.

Hierarchy, exactly as the minions (Runtime/Battle/EnemyRig.cs finds the joints BY NAME):
  root CHR_Boss
    Body                      torso, pauldrons, head, crest, back plates, tassets
    ArmL, ArmR                the arms hang from the shoulders; ArmR (at -X) carries the weapon
      Weapon (child of ArmR)  the halberd, turned about the hand by the wrist
    ThighL/R -> ShinL/R -> FootL/R    legs, three joints each (hip, knee, ankle) for the foot IK
Left = +X (the unit's left), front = Blender -Y, Z up, 1 unit = 1 m. Axis, scale and export follow
Docs/ART_CONVENTIONS.md (not modified).

Run in BACKGROUND mode, like the minions (no window; the foreground route failed and is not used):
    blender -b --python-exit-code 1 --python Tools/blender/model_chr_boss.py      (BS_ROOT = repo root)
Out:
    ArtSource/Blender/CHR_Boss.blend
    UnityProject/Assets/_Game/Resources/Models/Enemies/CHR_Boss.fbx
    Evidence/art/CHR_Boss/<BS_ROUND, default r01>/CHR_Boss_{hero34,front,side,low}.jpg, CHR_Boss_gamecam.jpg
    .../<round>_done.txt after everything succeeded, .../<round>_FAILED.txt with the traceback otherwise
"""
import math
import os
import sys
import traceback

sys.path.insert(0, os.path.join(os.environ["BS_ROOT"], "Tools", "blender"))
import bpy
from mathutils import Matrix, Vector

import bs_export
import bs_model as M
import bs_render

ROOT = os.environ["BS_ROOT"]
ROUND = os.environ.get("BS_ROUND", "r01")
OUT = os.path.join(ROOT, "Evidence", "art", "CHR_Boss", ROUND)
BLEND = os.path.join(ROOT, "ArtSource", "Blender", "CHR_Boss.blend")
FBX_DIR = os.path.join(ROOT, "UnityProject", "Assets", "_Game", "Resources", "Models", "Enemies")
NAME = "CHR_Boss"

DM, BZ, GD, RD, GL, JG = "BS_DarkMetal", "BS_Bronze", "BS_Gold", "BS_EnemyRed", "BS_LanternGlow", "BS_JadeGlow"

# Joint heights (metres). The legs are two equal bones, so the foot IK has a knee to bend.
LEG_X, HIP_Z, KNEE_Z, ANKLE_Z = 0.55, 2.75, 1.55, 0.42
ARM_X, SHOULDER_Z = 1.42, 3.92
BODY_Z = 3.05
HAL_TILT = 14.0                       # degrees the halberd leans forward at rest
HAL_HAND = (-ARM_X, -0.10, 1.50)      # where the hand holds it, 0.9 m above the butt


# ------------------------------------------------------------------ scene helpers (as model_chr_enemies.py)

def _root(name, loc=(0.0, 0.0, 0.0)):
    ob = bpy.data.objects.new(name, None)
    bpy.context.collection.objects.link(ob)
    ob.location = loc
    return ob


def _parent(child, parent):
    """Identity parent-inverse and an explicit local transform: "Apply Transform" mis-places children that rely
    on matrix_parent_inverse (see model_chr_enemies.py and bs_export)."""
    bpy.context.view_layer.update()
    world = child.matrix_world.copy()
    child.parent = parent
    child.matrix_parent_inverse = Matrix.Identity(4)
    child.matrix_world = world
    bpy.context.view_layer.update()


def J(name, origin, parts, parent):
    """A joint: an Empty at `origin` with one single-material mesh per material below it."""
    joint = _root(name, origin)
    groups = {}
    for p in parts:
        groups.setdefault(p.data.materials[0].name, []).append(p)
    for role, grp in groups.items():
        _parent(M.finish(grp, name + "_" + role.split("_", 1)[1], origin=origin), joint)
    _parent(joint, parent)
    return joint


def boss_objects():
    out = []

    def walk(ob):
        out.append(ob)
        for c in sorted(ob.children, key=lambda o: o.name):
            walk(c)
    walk(bpy.data.objects[NAME])
    return out


# ------------------------------------------------------------------ the model

def build():
    root = _root(NAME)

    body = [
        M.box("Pelvis", (1.50, 0.92, 0.52), (0, 0, 2.96), DM, bev=0.03),
        M.box("Belt", (1.62, 1.00, 0.14), (0, 0, 3.22), BZ, bev=0.02),
        M.box("Buckle", (0.34, 0.06, 0.22), (0, -0.53, 3.21), GD, bev=0.01),
        M.cyl("Torso", 1.00, 1.17, 3.28, DM, verts=8, rot_deg=22.5, bev=0.03),
        M.box("ChestPlate", (1.36, 0.10, 0.86), (0, -0.96, 3.86), DM, bev=0.025),
        M.box("ChestEdgeTop", (1.42, 0.06, 0.06), (0, -1.00, 4.27), BZ, bev=0.01),
        M.box("ChestEdgeBot", (1.42, 0.06, 0.06), (0, -1.00, 3.45), BZ, bev=0.01),
        M.box("ChestEdgeL", (0.06, 0.06, 0.86), (0.68, -1.00, 3.86), BZ, bev=0.01),
        M.box("ChestEdgeR", (0.06, 0.06, 0.86), (-0.68, -1.00, 3.86), BZ, bev=0.01),
        M.cyl("Collar", 0.62, 0.16, 4.43, RD, verts=8, rot_deg=22.5, bev=0.02),
        M.box("SidePanelL", (0.06, 0.90, 0.90), (0.93, 0, 3.86), RD, bev=0.01),
        M.box("SidePanelR", (0.06, 0.90, 0.90), (-0.93, 0, 3.86), RD, bev=0.01),
        # the rift core and the cracks running out of it
        M.sphere("Core", 0.20, (0, -1.02, 3.92), JG, seg=12, rings=8, scale=(1.0, 0.5, 1.2)),
        M.torus("CoreRing", 0.30, 0.05, (0, -1.00, 3.92), BZ, rot_deg=(90, 0, 0)),
        M.box("Crack0", (0.035, 0.03, 0.46), (0.33, -1.025, 4.12), JG, rot_deg=(0, 38, 0), bev=0.0),
        M.box("Crack1", (0.035, 0.03, 0.40), (-0.30, -1.025, 4.10), JG, rot_deg=(0, -42, 0), bev=0.0),
        M.box("Crack2", (0.030, 0.03, 0.36), (0.38, -1.025, 3.68), JG, rot_deg=(0, -52, 0), bev=0.0),
        M.box("Crack3", (0.030, 0.03, 0.32), (-0.36, -1.025, 3.66), JG, rot_deg=(0, 48, 0), bev=0.0),
        # neck and head
        M.cyl("Neck", 0.30, 0.18, 4.45, DM, verts=8, bev=0.0),
        M.box("Head", (0.66, 0.72, 0.56), (0, -0.02, 4.86), DM, bev=0.03),
        M.box("Mask", (0.52, 0.08, 0.40), (0, -0.40, 4.80), BZ, bev=0.02),
        M.box("MaskSlit", (0.06, 0.03, 0.22), (0, -0.445, 4.72), DM, bev=0.0),
        M.box("EyeL", (0.13, 0.03, 0.045), (0.14, -0.445, 4.93), JG, bev=0.0),
        M.box("EyeR", (0.13, 0.03, 0.045), (-0.14, -0.445, 4.93), JG, bev=0.0),
        M.box("Brow", (0.62, 0.12, 0.09), (0, -0.38, 5.07), BZ, bev=0.01),
        M.cyl("Helmet", 0.40, 0.24, 5.10, DM, verts=8, rot_deg=22.5, bev=0.02, r_top=0.22),
        M.cyl("HelmetRim", 0.43, 0.06, 5.08, BZ, verts=8, rot_deg=22.5, bev=0.0),
        M.box("Crest", (0.08, 0.62, 0.36), (0, 0.02, 5.38), RD, bev=0.01),
        M.box("CrestTip", (0.05, 0.30, 0.16), (0, -0.05, 5.62), GD, bev=0.0),
        # back: the housing and three hanging lacquer plates (the cape)
        M.box("Backpack", (1.10, 0.36, 1.05), (0, 0.92, 3.92), DM, bev=0.03),
        M.box("VentL", (0.10, 0.05, 0.60), (0.28, 1.12, 3.92), JG, bev=0.0),
        M.box("VentR", (0.10, 0.05, 0.60), (-0.28, 1.12, 3.92), JG, bev=0.0),
        M.box("Cape0", (1.70, 0.07, 0.70), (0, 1.12, 3.30), RD, rot_deg=(12, 0, 0), bev=0.01),
        M.box("Cape1", (1.62, 0.07, 0.70), (0, 1.27, 2.62), RD, rot_deg=(12, 0, 0), bev=0.01),
        M.box("Cape2", (1.54, 0.07, 0.70), (0, 1.41, 1.94), RD, rot_deg=(12, 0, 0), bev=0.01),
        # tassets: short plates from the belt, above the knee line so the legs never pass through them
        M.box("TassetF", (1.10, 0.07, 0.50), (0, -0.54, 2.90), RD, bev=0.01),
        M.box("TassetB", (1.10, 0.07, 0.50), (0, 0.54, 2.90), RD, bev=0.01),
        M.box("TassetSideL", (0.07, 0.80, 0.55), (0.95, 0, 2.88), RD, bev=0.01),
        M.box("TassetSideR", (0.07, 0.80, 0.55), (-0.95, 0, 2.88), RD, bev=0.01),
    ]
    for s in (-1, 1):
        # pauldrons: three tiers stepping down and out, each with a bronze edge; a red stripe along the top
        body += [
            M.box("Pauldron%d" % s, (1.00, 1.25, 0.30), (1.30 * s, 0, 4.12), DM, rot_deg=(0, -12 * s, 0), bev=0.04),
            M.box("PauldronTrim%d" % s, (1.06, 1.31, 0.06), (1.32 * s, 0, 4.29), BZ, rot_deg=(0, -12 * s, 0), bev=0.01),
            M.box("PauldronStripe%d" % s, (0.20, 1.31, 0.045), (1.40 * s, 0, 4.335), RD, rot_deg=(0, -12 * s, 0), bev=0.0),
            M.box("PauldronLow%d" % s, (0.86, 1.10, 0.24), (1.44 * s, 0, 3.82), DM, rot_deg=(0, -22 * s, 0), bev=0.03),
            M.box("PauldronLowTrim%d" % s, (0.90, 1.14, 0.05), (1.45 * s, 0, 3.69), BZ, rot_deg=(0, -22 * s, 0), bev=0.01),
            M.box("PauldronLow2%d" % s, (0.72, 0.96, 0.20), (1.57 * s, 0, 3.52), DM, rot_deg=(0, -30 * s, 0), bev=0.03),
            M.box("Horn%d" % s, (0.10, 0.10, 0.55), (0.44 * s, 0.02, 5.18), BZ, rot_deg=(0, 32 * s, 0), bev=0.01),
        ]
    J("Body", (0, 0, BODY_Z), body, root)

    def arm(side):
        """side +1 = the unit's left (an open gauntlet), -1 = its right (the halberd)."""
        x = ARM_X * side
        dark = [M.box("UpperArm", (0.50, 0.56, 1.15), (x, 0, 3.34), DM, bev=0.03),
                M.box("Forearm", (0.46, 0.50, 1.05), (x, -0.03, 2.18), DM, bev=0.03)]
        bronze = [M.sphere("Shoulder", 0.30, (x, 0, SHOULDER_Z), BZ, seg=10, rings=6),
                  M.sphere("Elbow", 0.24, (x, 0, 2.76), BZ, seg=10, rings=6),
                  M.box("Bracer", (0.52, 0.56, 0.30), (x, -0.03, 1.90), BZ, bev=0.02),
                  M.box("Fist", (0.40, 0.40, 0.38), (x, -0.06, 1.56), BZ, bev=0.02)]
        red = [M.box("ArmPlate", (0.30, 0.06, 0.70), (x, -0.30, 3.40), RD, bev=0.01)]
        if side > 0:
            bronze.append(M.box("KnuckleGuard", (0.46, 0.14, 0.30), (x, -0.30, 1.60), BZ, bev=0.015))
        return J("ArmL" if side > 0 else "ArmR", (x, 0, SHOULDER_Z), dark + bronze + red, root)

    def leg(side):
        x = LEG_X * side
        hip, knee = (x, 0, HIP_Z), (x, 0, KNEE_Z)
        thigh = J("ThighL" if side > 0 else "ThighR", hip,
                  [M.box("Thigh", (0.64, 0.66, 1.15), (x, 0, 2.15), DM, bev=0.03),
                   M.sphere("HipJoint", 0.30, hip, BZ, seg=10, rings=6),
                   M.box("ThighPlate", (0.50, 0.07, 0.70), (x, -0.35, 2.25), RD, bev=0.01)], root)
        shin = J("ShinL" if side > 0 else "ShinR", knee,
                 [M.box("Shin", (0.60, 0.62, 1.10), (x, 0, 1.00), DM, bev=0.03),
                  M.sphere("Knee", 0.30, knee, BZ, seg=10, rings=6),
                  M.box("Greave", (0.50, 0.08, 0.80), (x, -0.33, 1.00), BZ, bev=0.01)], thigh)
        foot = J("FootL" if side > 0 else "FootR", (x, 0, ANKLE_Z),
                 [M.box("Boot", (0.85, 1.40, 0.42), (x, -0.20, 0.21), DM, bev=0.03),
                  M.box("Toe", (0.85, 0.25, 0.26), (x, -0.78, 0.13), BZ, bev=0.02),
                  M.box("Heel", (0.70, 0.20, 0.20), (x, 0.40, 0.10), BZ, bev=0.015)], shin)
        return thigh, shin, foot

    arm(1)
    arm_r = arm(-1)
    leg(1), leg(-1)

    # The halberd: a child of the right arm, standing on the hand so the rig can turn it about the wrist.
    # The axe blade stands out SIDEWAYS with its broad faces to the front and the back: the battle camera looks
    # at the Boss head-on, so a blade set in the plane of the swing (the first round) was only a thin edge there.
    t = math.radians(HAL_TILT)
    d = Vector((0.0, -math.sin(t), math.cos(t)))          # along the shaft, toward the blade
    out = Vector((-1.0, 0.0, 0.0))                        # away from the body (the right arm is at -X)
    back = Vector((0.0, 1.0, 0.0))                        # behind the shaft (the beak)
    hand = Vector(HAL_HAND)
    tilt = (HAL_TILT, 0, 0)
    shaft = [M.box("Shaft", (0.11, 0.11, 4.20), tuple(hand + d * 1.20), DM, rot_deg=tilt, bev=0.012)]
    bands = [M.box("Band%d" % i, (0.15, 0.15, 0.12), tuple(hand + d * k), BZ, rot_deg=tilt, bev=0.01)
             for i, k in enumerate((-0.60, 0.50, 1.70, 2.20))]
    bands += [M.box("Butt", (0.17, 0.17, 0.22), tuple(hand - d * 0.98), BZ, rot_deg=tilt, bev=0.015),
              M.box("TopSpike", (0.085, 0.085, 0.55), tuple(hand + d * 3.56), BZ, rot_deg=tilt, bev=0.01),
              M.box("Beak", (0.07, 0.22, 0.12), tuple(hand + d * 2.62 + back * 0.17), BZ, rot_deg=tilt, bev=0.01),
              M.box("BeakTip", (0.04, 0.18, 0.06), tuple(hand + d * 2.60 + back * 0.36), GD, rot_deg=tilt, bev=0.0)]
    blade = [M.box("Blade", (0.66, 0.06, 1.00), tuple(hand + d * 2.78 + out * 0.36), DM, rot_deg=tilt, bev=0.012)]
    edge = [M.box("Edge", (0.10, 0.03, 0.95), tuple(hand + d * 2.78 + out * 0.66), GD, rot_deg=tilt, bev=0.0),
            M.box("SpikeTip", (0.045, 0.045, 0.20), tuple(hand + d * 3.92), GD, rot_deg=tilt, bev=0.0)]
    glow = [M.sphere("RiftEye", 0.07, tuple(hand + d * 2.40 + out * 0.11), JG, seg=10, rings=6, scale=(1.0, 0.5, 1.0))]
    J("Weapon", tuple(hand), shaft + bands + blade + edge + glow, arm_r)
    return {"root": root}


# ------------------------------------------------------------------ export and review renders

def export(root):
    """FBX with the root on the origin (pivot = ground contact)."""
    bs_export.export_fbx(os.path.join(FBX_DIR, NAME + ".fbx"), objects=boss_objects(), bake_transform=False)


def info():
    bpy.context.view_layer.update()
    objs = boss_objects()
    pts = [ob.matrix_world @ v.co for ob in objs if ob.type == "MESH" for v in ob.data.vertices]
    lo = [min(p[i] for p in pts) for i in range(3)]
    hi = [max(p[i] for p in pts) for i in range(3)]
    tris = sum(M.tri_count(ob) for ob in objs if ob.type == "MESH")
    joints = [ob.name for ob in objs if ob.type == "EMPTY" and ob.name != NAME]
    meshes = sorted(ob.name for ob in objs if ob.type == "MESH")
    line = "[%s] height=%.2f length=%.2f width=%.2f lowest=%.3f tris=%d meshes=%d joints=%s" % (
        NAME, hi[2] - lo[2], hi[1] - lo[1], hi[0] - lo[0], lo[2], tris, len(meshes), ",".join(joints))
    print(line, flush=True)
    return line + "\nmesh list: " + ", ".join(meshes)


# The Player's battle camera since build Q104 (Evidence/Q112_base/result.json): Unity position (0, 30, -50),
# rotation (24, 0, 0), vertical FOV 41.4, 1600x900. Blender is (x, -z, y).
GAMECAM_AT = Vector((0.0, 50.0, 30.0))
GAMECAM_DOWN = math.radians(24.0)
GAMECAM_FOV = 41.4


def gamecam(name):
    cam = bpy.data.objects.get("QC_GameCam")
    if cam is None:
        cd = bpy.data.cameras.new("QC_GameCam")
        cd.sensor_fit = "VERTICAL"
        cd.clip_end = 2000.0
        cam = bpy.data.objects.new("QC_GameCam", cd)
        bpy.context.collection.objects.link(cam)
    cam.data.angle_y = math.radians(GAMECAM_FOV)
    cam.location = GAMECAM_AT
    cam.rotation_euler = Vector((0.0, -math.cos(GAMECAM_DOWN), -math.sin(GAMECAM_DOWN))).to_track_quat("-Z", "Y").to_euler()
    sc = bpy.context.scene
    sc.camera = cam
    sc.render.resolution_x, sc.render.resolution_y = 1600, 900
    sc.render.filepath = os.path.join(OUT, name + ".jpg")
    bpy.ops.render.render(write_still=True)
    print("[RENDER]", sc.render.filepath, flush=True)


def gamecam_renders():
    """The real battle camera, with the Boss where it strikes the core (Unity z = -12), facing the camera as it
    does there (its front is Blender -Y, so it is turned round), next to two 1.9 m stand-ins for the minions;
    then from the same camera where it enters, at the middle outer gate M1 (rule (0.27, 7.90) units ->
    Unity (0.43, 0, 12.64))."""
    root = bpy.data.objects[NAME]
    root.location = (0.0, 12.0, 0.0)
    root.rotation_euler = (0.0, 0.0, math.pi)
    minions = [M.box("QC_Minion", (0.9, 0.6, 1.90), (-2.6, 12.5, 0.95), DM, bev=0.04),
               M.box("QC_Minion2", (0.9, 0.6, 1.90), (-4.2, 13.4, 0.95), DM, bev=0.04)]
    M.box("QC_Ground", (400, 400, 0.2), (0, 0.0, -0.1), "BS_Stone", bev=0.0)
    gamecam("CHR_Boss_gamecam")
    root.location = (0.43, -12.64, 0.0)
    for ob in minions:
        ob.hide_render = True
    gamecam("CHR_Boss_gamecam_gate")
    for ob in minions:
        bpy.data.objects.remove(ob, do_unlink=True)
    bpy.data.objects["QC_Ground"].hide_render = True


# The poses of EnemyRig.Look.Boss (2026-11-28): (name, the arm's turn about the shoulder, the weapon's turn about
# the hand), degrees, + is back. At the strike the blade reaches the ground in front of the hand.
POSES = (("rest", 0.0, 0.0), ("windup", -95.0, 120.0), ("strike", -25.0, -85.0))


def clone(src, tag, parent=None):
    c = src.copy()
    c.name = tag + "_" + src.name
    bpy.context.collection.objects.link(c)
    c.parent = parent
    for ch in src.children:
        clone(ch, tag, c)
    return c


def pose_renders():
    """Three copies of the Boss in the poses the rig's slam goes through (EnemyRig: the arm turns about the
    shoulder on the lateral axis, + is back; the weapon turns about the hand): once together from the battle
    camera, for their size on screen, then each alone from near by, for the pose. Review only: the copies share
    the meshes and are never exported or saved."""
    src = bpy.data.objects[NAME]
    src.location = (0.0, 0.0, 0.0)
    src.rotation_euler = (0.0, 0.0, math.pi)          # facing the camera
    engine = os.environ.get("BS_ENGINE", "BLENDER_EEVEE")
    xs = []
    for i, (tag, arm, wrist) in enumerate(POSES):
        tag_ = "QC_" + tag
        xs.append((1 - i) * 6.5)
        r = clone(src, tag_)
        r.location = (xs[-1], 14.0, 0.0)
        bpy.data.objects[tag_ + "_ArmR"].rotation_euler = (math.radians(arm), 0.0, 0.0)
        bpy.data.objects[tag_ + "_Weapon"].rotation_euler = (math.radians(wrist), 0.0, 0.0)
    src.hide_render = True
    cam = bpy.data.objects["QC_GameCam"]
    cam.location = GAMECAM_AT + Vector((0.0, 14.0, 0.0))
    sc = bpy.context.scene
    sc.camera = cam
    sc.render.resolution_x, sc.render.resolution_y = 1920, 900
    sc.render.filepath = os.path.join(OUT, "CHR_Boss_poses.jpg")
    bpy.ops.render.render(write_still=True)
    print("[RENDER]", sc.render.filepath, flush=True)
    for i, (tag, arm, wrist) in enumerate(POSES):
        for j, (other, _, _) in enumerate(POSES):
            show = i == j
            for ob in bpy.data.objects:
                if ob.name.startswith("QC_" + other + "_"):
                    ob.hide_render = not show
        # Alone, the copy faces Blender -Y again, which is the front to bs_render's cameras.
        bpy.data.objects["QC_" + tag + "_" + NAME].rotation_euler = (0.0, 0.0, 0.0)
        bs_render.render_views(OUT, "CHR_Boss_pose_" + tag, focus=(xs[i], 14.0, 3.0), size=11.5,
                               views=("hero34", "front"), proxy=False, engine=engine)


def main():
    # The start-up file carries the default cube, camera and light: not part of the model, never saved or rendered.
    for ob in list(bpy.data.objects):
        bpy.data.objects.remove(ob, do_unlink=True)
    bs_export.setup_scene_units()
    os.makedirs(OUT, exist_ok=True)
    os.makedirs(FBX_DIR, exist_ok=True)
    build()
    lines = ["round=" + ROUND, "blend=" + BLEND]
    os.makedirs(os.path.dirname(BLEND), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=BLEND)
    export(None)
    lines.append(info())
    engine = os.environ.get("BS_ENGINE", "BLENDER_EEVEE")
    bs_render.render_views(OUT, NAME, focus=(0, -0.3, 2.7), size=9.4, views=("hero34", "front", "side", "low"),
                           proxy=True, engine=engine)
    bpy.data.objects["BS_QC_Human"].hide_render = True
    bpy.data.objects["BS_QC_Head"].hide_render = True
    gamecam_renders()
    pose_renders()
    lines.append("renders=" + ",".join(sorted(f for f in os.listdir(OUT) if f.endswith(".jpg"))))
    with open(os.path.join(OUT, ROUND + "_done.txt"), "w", encoding="utf-8") as f:
        f.write("\n".join(lines) + "\n")
    print("[DONE]", " ".join(lines), flush=True)


if __name__ == "__main__":
    try:
        main()
    except Exception:
        os.makedirs(OUT, exist_ok=True)
        with open(os.path.join(OUT, ROUND + "_FAILED.txt"), "w", encoding="utf-8") as f:
            f.write(traceback.format_exc())
        traceback.print_exc()
        sys.stdout.flush()
        sys.stderr.flush()
        raise
