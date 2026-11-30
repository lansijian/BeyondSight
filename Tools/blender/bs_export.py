"""Shared Blender -> Unity export helper. Every BeyondSight Blender script uses this.

Conventions (verified by Unity import test, see Docs/ART_CONVENTIONS.md):
  * 1 Blender unit = 1 metre. Scene unit scale 1.0.
  * Blender is Z-up. An object's FRONT faces Blender -Y (the Blender "front view" camera looks at it).
  * Export: forward=-Z, up=Y, FBX_SCALE_ALL, apply transforms. Unity then shows 1 unit = 1 m.
"""
import os
import bpy


def repo_root():
    return os.environ.get("BS_ROOT") or os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))


def setup_scene_units():
    s = bpy.context.scene
    s.unit_settings.system = "METRIC"
    s.unit_settings.scale_length = 1.0


def export_fbx(path, objects=None, armature_anim=False, all_actions=False, bake_transform=True):
    """Export `objects` (default: every visible object) to an FBX at `path`.

    bake_transform is the exporter's "Apply Transform" (the convention for the flat environment models). Pass
    False for a NESTED hierarchy: on this Blender (5.3) the option mis-places children of a parent that does not
    stand on the origin. In the enemy rigs every mesh ended up about 2 m from its joint and the whole model was
    squashed (height 1.94 -> 1.45). Measured 2026-11-25 with the four bake/scale combinations; with the option off
    the file re-imports with every mesh origin on its joint and the modelled height.
    """
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    objs = objects if objects is not None else [o for o in bpy.context.scene.objects if o.visible_get()]
    for o in objs:
        o.select_set(True)
    bpy.ops.export_scene.fbx(
        filepath=path,
        use_selection=True,
        object_types={"MESH", "ARMATURE", "EMPTY"},
        global_scale=1.0,
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        bake_space_transform=bake_transform,
        use_mesh_modifiers=True,
        mesh_smooth_type="FACE",
        add_leaf_bones=False,
        use_armature_deform_only=True,
        bake_anim=armature_anim,
        bake_anim_use_all_actions=all_actions,
        bake_anim_use_nla_strips=False,
        bake_anim_force_startend_keying=True,
        bake_anim_simplify_factor=0.0,
        path_mode="STRIP",
    )
    print("[EXPORT]", path, os.path.getsize(path), "bytes")
