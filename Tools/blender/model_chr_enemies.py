"""CHR_Armored / CHR_Spearman / CHR_Runner - the three minions of the battle slice (甲卒 / 掷矛者 / 疾影), v2.

Mechanical units in the language of REF04 (dark machine soldiers and red mechanical crawlers), replacing the
first blockout attempt of 2026-11-25 morning, which never ran. Three silhouettes that do not depend on colour:

  CHR_Armored   甲卒    heavy gunmetal soldier, layered pauldrons, tower shield and hammer     wide block, 1.90 m
  CHR_Spearman  掷矛者  slim dark soldier, red lacquer plates, long spear held diagonally       a diagonal line
  CHR_Runner    疾影    low red-lacquered quadruped crawler, head first, blade legs            low and long

Palette: BS_DarkMetal bodies (enemy = dark against the pale stone), BS_BlossomDeep red lacquer as the hostile
accent, BS_Bronze/BS_Gold joints and trims, BS_LanternGlow eyes and vents. Everything else in the scene is beige
stone and bronze, so red-and-black reads as "enemy" at a glance.

Hierarchy: every animated part is an EMPTY standing on its joint, with ONE single-material MESH per material
below it ("<joint>_<role>"). The battle adapter (Runtime/Battle/EnemyRig.cs) finds joints BY NAME and drives them
as world-space rotations of their rest pose; the tint of each mesh (hit flash, frost) is its own material's base
colour times a factor, so the shared BS_* materials are never copied or edited.

  Body, ArmL, ArmR                      bipeds; ArmR carries the weapon
  ThighL/R -> ShinL/R -> FootL/R        biped legs, three joints each (hip, knee, ankle) for the foot IK
  ThighFL/FR/BL/BR -> Shin.. -> Foot..  crawler legs (F front, B back, L left, R right)
  Spear (child of ArmR), SpearTip       spearman: hidden while the spear is in flight

Front = Blender -Y, Z up, 1 unit = 1 m. Axis, scale and export follow Docs/ART_CONVENTIONS.md (not modified).

Run in BACKGROUND mode (no window; the foreground route failed and is not used any more):
    blender -b --python-exit-code 1 --python Tools/blender/model_chr_enemies.py      (BS_ROOT = repo root)
Out:
    ArtSource/Blender/CHR_Enemies.blend
    UnityProject/Assets/_Game/Resources/Models/Enemies/CHR_{Armored,Spearman,Runner}.fbx
    Evidence/art/CHR_Enemies/<BS_ROUND, default r02>/CHR_*_{hero34,front,side}.jpg, CHR_Enemies_{lineup,gamecam}.jpg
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
ROUND = os.environ.get("BS_ROUND", "r02")
OUT = os.path.join(ROOT, "Evidence", "art", "CHR_Enemies", ROUND)
BLEND = os.path.join(ROOT, "ArtSource", "Blender", "CHR_Enemies.blend")
FBX_DIR = os.path.join(ROOT, "UnityProject", "Assets", "_Game", "Resources", "Models", "Enemies")

DM, BZ, GD, RD, GL, WD = "BS_DarkMetal", "BS_Bronze", "BS_Gold", "BS_EnemyRed", "BS_LanternGlow", "BS_Wood"
LINEUP = {"CHR_Armored": -2.0, "CHR_Spearman": 0.0, "CHR_Runner": 2.0}
ORDER = ("CHR_Armored", "CHR_Spearman", "CHR_Runner")


# ------------------------------------------------------------------ scene helpers

def _root(name, loc=(0.0, 0.0, 0.0)):
    ob = bpy.data.objects.new(name, None)
    bpy.context.collection.objects.link(ob)
    ob.location = loc
    return ob


def _parent(child, parent):
    """Parent with an IDENTITY parent-inverse matrix and the child's local transform written out explicitly.

    The FBX exporter's "Apply Transform" option (bs_export) mis-places children that rely on
    matrix_parent_inverse: in the exported file every mesh sat about 2 m from its joint and orbited it when the
    joint turned (Tools/blender/inspect_enemy_fbx.py shows both files side by side). Children with identity
    inverse and an explicit local transform export correctly; that is what the older, flat environment models did
    by accident (their parent stood on the origin)."""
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
    meshes = [M.finish(grp, name + "_" + role.split("_", 1)[1], origin=origin) for role, grp in groups.items()]
    for m in meshes:
        _parent(m, joint)
    _parent(joint, parent)
    return joint


def eye(name, r, loc, spread=(1.0, 0.4, 1.0)):
    """A glowing lens (eye, core, vent)."""
    return M.sphere(name, r, loc, GL, seg=8, rings=5, scale=spread)


def enemy_objects(name):
    root = bpy.data.objects.get(name)
    if root is None:
        return []
    out = [root]

    def walk(ob):
        for c in sorted(ob.children, key=lambda o: o.name):
            out.append(c)
            walk(c)
    walk(root)
    return out


# ------------------------------------------------------------------ 甲卒 CHR_Armored: heavy gunmetal soldier, 1.90 m, shield + hammer

def build_armored():
    root = _root("CHR_Armored")
    body = [
        M.cyl("Torso", 0.28, 0.50, 1.03, DM, verts=6, rot_deg=30, bev=0.03, r_top=0.40),
        M.box("Pelvis", (0.46, 0.30, 0.18), (0, 0, 0.99), DM, bev=0.02),
        M.box("Belt", (0.50, 0.34, 0.06), (0, 0, 1.08), BZ, bev=0.01),
        M.cyl("Neck", 0.09, 0.08, 1.53, DM, verts=8, bev=0.0),
        M.box("Head", (0.28, 0.30, 0.24), (0, -0.01, 1.70), DM, bev=0.025),
        M.box("Crest", (0.04, 0.30, 0.12), (0, 0.0, 1.86), BZ, bev=0.01),
        M.box("ChestPlate", (0.42, 0.06, 0.30), (0, -0.25, 1.34), BZ, bev=0.02),
        M.box("ChestStripe", (0.12, 0.07, 0.34), (0, -0.265, 1.32), RD, bev=0.01),
        eye("Core", 0.06, (0, -0.30, 1.36)),
        M.box("Visor", (0.22, 0.03, 0.05), (0, -0.165, 1.71), GL, bev=0.0),
        M.box("Backpack", (0.40, 0.14, 0.36), (0, 0.28, 1.30), DM, bev=0.02),
    ]
    for s in (-1, 1):
        body += [
            M.box("Pauldron_%d" % s, (0.30, 0.38, 0.16), (0.50 * s, 0, 1.50), DM, rot_deg=(0, -10 * s, 0), bev=0.03),
            M.box("PauldronTrim_%d" % s, (0.34, 0.42, 0.04), (0.53 * s, 0, 1.59), BZ, rot_deg=(0, -10 * s, 0), bev=0.01),
            M.box("PauldronLow_%d" % s, (0.22, 0.30, 0.10), (0.60 * s, 0, 1.40), DM, rot_deg=(0, -20 * s, 0), bev=0.02),
            M.cyl("Pipe_%d" % s, 0.035, 0.20, 1.48, BZ, verts=8, bev=0.0, loc_xy=(0.13 * s, 0.31)),
        ]
    BODY = J("Body", (0, 0, 1.02), body, root)

    def arm(side):
        """side +1 = the unit's left (shield), -1 = its right (hammer)."""
        x = 0.52 * side
        dark = [M.sphere("Shoulder", 0.11, (x, 0, 1.50), DM, seg=10, rings=6),
                M.box("UpperArm", (0.16, 0.19, 0.30), (x, 0, 1.30), DM, bev=0.02),
                M.box("Forearm", (0.15, 0.17, 0.26), (x, -0.01, 1.04), DM, bev=0.02)]
        bronze = [M.sphere("Elbow", 0.075, (x, 0, 1.15), BZ, seg=8, rings=5),
                  M.box("Fist", (0.16, 0.16, 0.14), (x, -0.03, 0.90), BZ, bev=0.012)]
        if side > 0:
            bronze.insert(0, M.box("ShieldFrame", (0.04, 0.52, 0.80), (x + 0.09, -0.16, 1.14), BZ, bev=0.02))
            dark.insert(0, M.box("Shield", (0.06, 0.46, 0.74), (x + 0.11, -0.16, 1.14), DM, bev=0.02))
            extra = [M.box("ShieldStripe", (0.03, 0.10, 0.56), (x + 0.15, -0.16, 1.14), RD, bev=0.0),
                     M.sphere("ShieldBoss", 0.075, (x + 0.16, -0.16, 1.16), GD, seg=10, rings=6, scale=(0.4, 1, 1))]
        else:
            bronze.insert(0, M.box("HammerShaft", (0.05, 0.05, 0.84), (x, -0.12, 1.36), BZ, bev=0.006))
            dark.insert(0, M.box("HammerHead", (0.32, 0.22, 0.22), (x, -0.12, 1.80), DM, bev=0.02))
            extra = [M.box("HammerBand", (0.34, 0.24, 0.05), (x, -0.12, 1.92), BZ, bev=0.008),
                     M.box("HammerBand2", (0.34, 0.24, 0.05), (x, -0.12, 1.68), BZ, bev=0.008),
                     M.box("HammerFace", (0.05, 0.22, 0.22), (x - 0.17, -0.12, 1.80), GD, bev=0.008)]
        return J("ArmL" if side > 0 else "ArmR", (x, 0, 1.50), dark + bronze + extra, root)

    def leg(side):
        x = 0.20 * side
        hip, knee = (x, 0, 0.92), (x, 0, 0.50)
        thigh = J("ThighL" if side > 0 else "ThighR", hip,
                  [M.box("Thigh", (0.22, 0.26, 0.38), (x, 0, 0.71), DM, bev=0.02),
                   M.box("ThighPlate", (0.18, 0.05, 0.26), (x, -0.14, 0.70), BZ, bev=0.01)], root)
        shin = J("ShinL" if side > 0 else "ShinR", knee,
                 [M.box("Shin", (0.19, 0.22, 0.34), (x, 0, 0.31), DM, bev=0.02),
                  M.sphere("Knee", 0.085, knee, BZ, seg=10, rings=6),
                  M.box("Greave", (0.16, 0.05, 0.28), (x, -0.12, 0.30), BZ, bev=0.01)], thigh)
        foot = J("FootL" if side > 0 else "FootR", (x, 0, 0.14),
                 [M.box("Boot", (0.22, 0.36, 0.12), (x, -0.06, 0.06), DM, bev=0.015),
                  M.box("Toe", (0.22, 0.08, 0.07), (x, -0.24, 0.035), BZ, bev=0.01)], shin)
        return thigh, shin, foot

    arm_l, arm_r = arm(1), arm(-1)
    leg(1), leg(-1)
    return {"root": root, "focus": (0.0, -0.1, 1.0), "size": 3.6}


# ------------------------------------------------------------------ 掷矛者 CHR_Spearman: slim soldier + long spear, 1.87 m

SPEAR_TILT = 30.0          # degrees from vertical, tip leaning forward (-Y)
SPEAR_LEN = 2.20
SPEAR_HAND = (-0.28, -0.05, -0.62)      # relative to the shoulder joint


def spear_dir():
    t = math.radians(SPEAR_TILT)
    return Vector((0.0, -math.sin(t), math.cos(t)))


def build_spearman():
    root = _root("CHR_Spearman")
    body = [
        M.cyl("Torso", 0.15, 0.50, 1.06, DM, verts=8, rot_deg=22.5, bev=0.015, r_top=0.24),
        M.cyl("Pelvis", 0.15, 0.12, 0.96, DM, verts=8, rot_deg=22.5, bev=0.01),
        M.cyl("Neck", 0.05, 0.06, 1.56, DM, verts=8, bev=0.0),
        M.cyl("Head", 0.105, 0.20, 1.60, DM, verts=8, rot_deg=22.5, bev=0.012),
        M.box("ChestPlate", (0.26, 0.05, 0.30), (0, -0.165, 1.34), RD, bev=0.012),
        M.box("SkirtF", (0.26, 0.03, 0.36), (0, -0.15, 0.78), RD, bev=0.008),
        M.box("SkirtB", (0.26, 0.03, 0.36), (0, 0.15, 0.78), RD, bev=0.008),
        M.box("SkirtL", (0.03, 0.20, 0.32), (0.15, 0, 0.80), RD, bev=0.008),
        M.box("SkirtR", (0.03, 0.20, 0.32), (-0.15, 0, 0.80), RD, bev=0.008),
        M.box("Hood", (0.06, 0.30, 0.10), (0, 0.02, 1.83), RD, bev=0.01),
        M.box("Fin", (0.04, 0.06, 0.26), (0, 0.15, 1.70), RD, bev=0.0, rot_deg=(-20, 0, 0)),
        M.box("Belt", (0.30, 0.26, 0.06), (0, 0, 0.99), BZ, bev=0.01),
        M.box("PauldronL", (0.16, 0.24, 0.10), (0.30, 0, 1.54), BZ, bev=0.012),
        M.box("PauldronR", (0.10, 0.15, 0.06), (-0.26, 0, 1.55), BZ, bev=0.008),
        M.box("ShoulderCrest", (0.36, 0.06, 0.09), (0.02, -0.15, 1.62), RD, rot_deg=(0, 0, -8), bev=0.012),
        M.box("ChestSigil", (0.07, 0.035, 0.20), (0, -0.202, 1.31), GL, bev=0.006),
        M.box("Quiver", (0.14, 0.10, 0.36), (0, 0.21, 1.26), BZ, bev=0.012),
        eye("Eye", 0.04, (0, -0.115, 1.72)),
    ]
    for s in (-1, 1):
        body.append(M.box("SpareSpear_%d" % s, (0.03, 0.03, 0.90), (0.05 * s, 0.26, 1.46), WD, rot_deg=(15, 0, 0), bev=0.0))
    BODY = J("Body", (0, 0, 1.00), body, root)

    def arm(side):
        x = 0.27 * side
        dark = [M.box("UpperArm", (0.09, 0.10, 0.34), (x, 0, 1.36), DM, bev=0.012),
                M.box("Forearm", (0.08, 0.09, 0.28), (x, -0.01, 1.10), DM, bev=0.01)]
        bronze = [M.sphere("Elbow", 0.055, (x, 0, 1.18), BZ, seg=8, rings=5),
                  M.box("Hand", (0.09, 0.09, 0.09), (x, -0.03, 0.94), BZ, bev=0.008)]
        if side > 0:
            bronze.insert(0, M.sphere("Buckler", 0.15, (x + 0.09, -0.03, 1.16), BZ, seg=12, rings=6, scale=(0.22, 1, 1)))
        return J("ArmL" if side > 0 else "ArmR", (x, 0, 1.54), dark + bronze, root)

    def leg(side):
        x = 0.13 * side
        hip, knee = (x, 0, 0.94), (x, 0, 0.50)
        thigh = J("ThighL" if side > 0 else "ThighR", hip,
                  [M.box("Thigh", (0.13, 0.16, 0.40), (x, 0, 0.72), DM, bev=0.012)], root)
        shin = J("ShinL" if side > 0 else "ShinR", knee,
                 [M.box("Shin", (0.11, 0.13, 0.36), (x, 0, 0.30), DM, bev=0.01),
                  M.sphere("Knee", 0.065, knee, BZ, seg=8, rings=5),
                  M.box("Greave", (0.10, 0.04, 0.26), (x, -0.08, 0.30), BZ, bev=0.008)], thigh)
        foot = J("FootL" if side > 0 else "FootR", (x, 0, 0.12),
                 [M.box("Boot", (0.13, 0.28, 0.10), (x, -0.05, 0.05), DM, bev=0.012),
                  M.box("Toe", (0.13, 0.06, 0.06), (x, -0.19, 0.03), BZ, bev=0.006)], shin)
        return thigh, shin, foot

    arm(1)
    arm_r = arm(-1)
    leg(1)
    leg(-1)
    hand = Vector((-0.27, 0, 1.54)) + Vector(SPEAR_HAND)
    d = spear_dir()
    tilt = (SPEAR_TILT, 0, 0)
    SPEAR = J("Spear", tuple(hand),
              [M.box("Shaft", (0.04, 0.04, SPEAR_LEN), tuple(hand + d * 0.55), WD, rot_deg=tilt, bev=0.006),
               M.box("SpearHead", (0.07, 0.02, 0.28), tuple(hand + d * 1.60), BZ, rot_deg=tilt, bev=0.006),
               M.box("Butt", (0.055, 0.055, 0.06), tuple(hand - d * 0.55), BZ, rot_deg=tilt, bev=0.006)], arm_r)
    tip = _root("SpearTip", tuple(hand + d * 1.74))
    _parent(tip, SPEAR)
    return {"root": root, "focus": (0.0, -0.2, 1.1), "size": 4.4}


# ------------------------------------------------------------------ 疾影 CHR_Runner: red quadruped crawler, 1.42 m at the tail fin, 1.75 m long

def build_runner():
    root = _root("CHR_Runner")
    red = [M.box("Shell", (0.46, 1.00, 0.30), (0, 0.08, 0.92), RD, rot_deg=(10, 0, 0), bev=0.04),
           M.box("TopPlate", (0.30, 0.60, 0.08), (0, 0.10, 1.12), RD, rot_deg=(10, 0, 0), bev=0.015),
           M.box("Cowl", (0.36, 0.46, 0.26), (0, -0.70, 0.74), RD, rot_deg=(15, 0, 0), bev=0.035),
           M.box("Hump", (0.40, 0.36, 0.22), (0, 0.46, 1.08), RD, bev=0.035)]
    dark = [M.box("Belly", (0.50, 0.80, 0.14), (0, 0.06, 0.76), DM, bev=0.02),
            M.box("Neck", (0.22, 0.26, 0.18), (0, -0.48, 0.86), DM, rot_deg=(25, 0, 0), bev=0.02),
            M.box("MandibleL", (0.06, 0.32, 0.06), (0.12, -0.98, 0.62), DM, rot_deg=(0, 0, -18), bev=0.008),
            M.box("MandibleR", (0.06, 0.32, 0.06), (-0.12, -0.98, 0.62), DM, rot_deg=(0, 0, 18), bev=0.008),
            M.box("Tail", (0.05, 0.05, 0.38), (0, 0.70, 1.26), DM, rot_deg=(-30, 0, 0), bev=0.008),
            M.box("Fin", (0.03, 0.16, 0.22), (0, 0.76, 1.40), RD, rot_deg=(-30, 0, 0), bev=0.0)]
    bronze = [M.box("Spine", (0.08, 0.80, 0.05), (0, 0.10, 1.17), BZ, rot_deg=(10, 0, 0), bev=0.01),
              M.box("Brow", (0.32, 0.06, 0.06), (0, -0.92, 0.88), BZ, rot_deg=(15, 0, 0), bev=0.008),
              M.box("JawGuard", (0.38, 0.08, 0.07), (0, -0.94, 0.59), BZ, rot_deg=(8, 0, 0), bev=0.01),
              M.box("ShoulderRail", (0.58, 0.12, 0.07), (0, -0.34, 1.10), BZ, rot_deg=(10, 0, 0), bev=0.012)]
    glow = [eye("EyeL", 0.045, (0.09, -0.935, 0.76)), eye("EyeR", 0.045, (-0.09, -0.935, 0.76)),
            eye("JetL", 0.05, (0.10, 0.66, 1.02), (1, 0.4, 1)), eye("JetR", 0.05, (-0.10, 0.66, 1.02), (1, 0.4, 1))]
    for s in (-1, 1):
        dark.append(M.box("SideFrame_%d" % s, (0.06, 0.72, 0.16), (0.27 * s, 0.12, 0.86), DM, bev=0.012))
        bronze.append(M.cyl("Vent_%d" % s, 0.045, 0.16, 0.94, BZ, verts=8, bev=0.0, loc_xy=(0.10 * s, 0.62)))
    BODY = J("Body", (0, 0, 0.80), red + dark + bronze + glow, root)

    def leg(sx, front):
        y = -0.34 if front else 0.38
        tag = ("F" if front else "B") + ("L" if sx > 0 else "R")
        hip, knee = (0.28 * sx, y, 0.84), (0.28 * sx, y, 0.54)
        thigh = J("Thigh" + tag, hip,
                  [M.box("Upper", (0.09, 0.13, 0.30), (0.28 * sx, y, 0.69), DM, bev=0.012),
                   M.sphere("HipJoint", 0.07, hip, BZ, seg=8, rings=5)], root)
        shin = J("Shin" + tag, knee,
                 [M.box("Lower", (0.07, 0.09, 0.40), (0.28 * sx, y, 0.33), DM, bev=0.01),
                  M.sphere("KneeJoint", 0.055, knee, BZ, seg=8, rings=5)], thigh)
        foot = J("Foot" + tag, (0.28 * sx, y, 0.12),
                 [M.box("Claw", (0.08, 0.20, 0.09), (0.28 * sx, y - 0.05, 0.045), DM, bev=0.01),
                  M.box("ClawTip", (0.06, 0.07, 0.05), (0.28 * sx, y - 0.16, 0.025), BZ, bev=0.006)], shin)
        return thigh, shin, foot

    for sx in (-1, 1):
        leg(sx, True)
        leg(sx, False)
    return {"root": root, "focus": (0.0, -0.1, 0.8), "size": 3.4}


BUILDERS = {"CHR_Armored": build_armored, "CHR_Spearman": build_spearman, "CHR_Runner": build_runner}


# ------------------------------------------------------------------ export and review renders

def export(ev):
    """FBX with the root on the origin (pivot = ground contact). The line-up position is restored after."""
    root = ev["root"]
    keep = tuple(root.location)
    root.location = (0.0, 0.0, 0.0)
    bpy.context.view_layer.update()
    path = os.path.join(FBX_DIR, root.name + ".fbx")
    # bake_transform=False: these rigs are nested, and "Apply Transform" mis-places nested children (bs_export).
    bs_export.export_fbx(path, objects=enemy_objects(root.name), bake_transform=False)
    root.location = keep
    bpy.context.view_layer.update()
    return path


def info(name):
    bpy.context.view_layer.update()
    objs = enemy_objects(name)
    pts = [ob.matrix_world @ v.co for ob in objs if ob.type == "MESH" for v in ob.data.vertices]
    lo = [min(p[i] for p in pts) for i in range(3)]
    hi = [max(p[i] for p in pts) for i in range(3)]
    tris = sum(M.tri_count(ob) for ob in objs if ob.type == "MESH")
    joints = [ob.name for ob in objs if ob.type == "EMPTY" and ob is not bpy.data.objects[name]]
    line = "[%s] height=%.2f length=%.2f width=%.2f lowest=%.3f tris=%d meshes=%d joints=%s" % (
        name, hi[2] - lo[2], hi[1] - lo[1], hi[0] - lo[0], lo[2], tris, sum(1 for ob in objs if ob.type == "MESH"),
        ",".join(joints))
    print(line, flush=True)
    return line


def park_names(root_name, tag):
    """Object names are unique per file. After an enemy is exported, prefix its joints so the next enemy can use
    the same joint names (otherwise Blender makes them Body.001 and the adapter cannot find them in Unity)."""
    for ob in enemy_objects(root_name):
        if ob.type == "EMPTY" and ob is not bpy.data.objects[root_name] and not ob.name.startswith(tag):
            ob.name = tag + ob.name


def gamecam_render(path):
    """The Player's battle camera (Evidence/GateB02_shots/battle.json: Unity position (0,19,-33), pitch 22 deg,
    vertical FOV 46, 1600x900 -> Blender (x, -z, y)), so the models are judged at their real on-screen size."""
    M.box("QC_Ground", (60, 60, 0.2), (0, -14.0, -0.1), "BS_Stone", bev=0.0)
    cd = bpy.data.cameras.new("QC_GameCam")
    cd.sensor_fit = "VERTICAL"
    cd.angle_y = math.radians(46.0)
    cd.clip_end = 500.0
    cam = bpy.data.objects.new("QC_GameCam", cd)
    bpy.context.collection.objects.link(cam)
    cam.location = Vector((0.0, 33.0, 19.0))
    cam.rotation_euler = (Vector((0.0, -13.5, 0.0)) - cam.location).to_track_quat("-Z", "Y").to_euler()
    sc = bpy.context.scene
    sc.camera = cam
    sc.render.resolution_x, sc.render.resolution_y = 1600, 900
    sc.render.filepath = path
    bpy.ops.render.render(write_still=True)
    print("[RENDER]", path, flush=True)


def main():
    # The start-up file carries the default cube, camera and light: they are not part of any enemy and must not
    # be saved or rendered (they showed up in the r04/r05 reviews).
    for ob in list(bpy.data.objects):
        bpy.data.objects.remove(ob, do_unlink=True)
    bs_export.setup_scene_units()
    os.makedirs(OUT, exist_ok=True)
    os.makedirs(FBX_DIR, exist_ok=True)
    lines = ["round=" + ROUND, "blend=" + BLEND]
    first = True
    for name in ORDER:
        ev = BUILDERS[name]()
        lines.append(name + " fbx=" + export(ev))
        lines.append(info(name))
        bs_render.render_views(OUT, name, focus=ev["focus"], size=ev["size"], views=("hero34", "front", "side"),
                               proxy=first, engine=os.environ.get("BS_ENGINE", "BLENDER_EEVEE"))
        first = False
        park_names(name, name.split("_")[1][:3] + "_")
    for name, x in LINEUP.items():
        bpy.data.objects[name].location = (x, 0.0, 0.0)
    bpy.context.view_layer.update()
    os.makedirs(os.path.dirname(BLEND), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=BLEND)
    bs_render.render_views(OUT, "CHR_Enemies", focus=(0, 0, 0.95), size=8.0, views=("hero34",),
                           proxy=False, engine=os.environ.get("BS_ENGINE", "BLENDER_EEVEE"))
    gamecam_render(os.path.join(OUT, "CHR_Enemies_gamecam.jpg"))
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
