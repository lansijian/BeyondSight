"""Tower thumbnails for the HUD's cards (2026-11-26): each guard's own model, rendered from its .blend in Blender's
background mode as an RGBA PNG with a transparent background.

Until now a card had a key badge, a name and two lines of numbers, and nothing that showed the tower. The scene is
assembled at runtime, so the picture is made here, once, from the same source the game loads (ArtSource/Blender/
TWR_*.blend): no new model, no downloaded icon. The pose is the QC renderer's three-quarter view, closer, and the
light comes from the front left and low, as the game's sun does since the lighting study.

Writes UnityProject/Assets/_Game/Resources/Sprites/Hud/TWR_<id>.png (the cards read them at run time), and a QC copy
plus the three side by side to Evidence/art/HudThumbs/ (or the folder named by BS_THUMB_EVIDENCE, a bare name under
Evidence/art/). Evidence folders are write-once: name a new one for a new pass.
Run: D:\\blender\\blender.exe -b --factory-startup --python-exit-code 1 --python Tools/blender/hud_thumbs.py
"""
import math
import os
import shutil
import sys

ROOT = os.environ.get("BS_ROOT") or os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
os.environ["BS_ROOT"] = ROOT
sys.path.insert(0, os.path.join(ROOT, "Tools", "blender"))

import bpy  # noqa: E402
from mathutils import Vector  # noqa: E402
import bs_render  # noqa: E402

TOWERS = [("TWR_Bolt", "bolt"), ("TWR_Piercer", "piercer"), ("TWR_Frost", "frost")]
BLEND_DIR = os.path.join(ROOT, "ArtSource", "Blender")
OUT_DIR = os.path.join(ROOT, "UnityProject", "Assets", "_Game", "Resources", "Sprites", "Hud")
_ev = os.environ.get("BS_THUMB_EVIDENCE") or "HudThumbs"
EVID = os.path.join(ROOT, _ev) if os.path.isabs(_ev) else os.path.join(ROOT, "Evidence", "art", _ev)
RES = 320


def model_objects():
    """Meshes of the model itself: anything left in the file by an earlier QC session (BS_QC_*) is left out."""
    return [o for o in bpy.data.objects if o.type == "MESH" and not o.name.startswith("BS_QC_")]


def bounds(objs):
    lo = Vector((1e9, 1e9, 1e9))
    hi = Vector((-1e9, -1e9, -1e9))
    for o in objs:
        for c in o.bound_box:
            p = o.matrix_world @ Vector(c)
            lo = Vector(map(min, lo, p))
            hi = Vector(map(max, hi, p))
    return lo, hi


def render(name, guard_id, prefix="TWR_", evidence=None):
    """One model as a thumbnail. `prefix` names the file (<prefix><guard_id>.png in Resources/Sprites/Hud); the tower
    cards use TWR_, the upgrade cards' medallions UPG_ (hud_thumbs_upg.py)."""
    blend = os.path.join(BLEND_DIR, name + ".blend")
    bpy.ops.wm.open_mainfile(filepath=blend)
    for o in [o for o in bpy.data.objects if o.name.startswith("BS_QC_")]:
        bpy.data.objects.remove(o, do_unlink=True)
    objs = model_objects()
    if not objs:
        raise SystemExit("no mesh in " + blend)
    lo, hi = bounds(objs)
    size = max(hi - lo)
    focus = (lo + hi) * 0.5
    # Everything the tower reflects comes from the QC sky and its sun; the sun from the front left, low (elev 30).
    bs_render._world(0.18, 42.0, -35.0)
    bs_render._sun(2.6, 30.0, 35.0)
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_EEVEE"
    try:
        sc.eevee.taa_render_samples = 48
    except Exception:
        pass
    sc.render.resolution_x = sc.render.resolution_y = RES
    sc.render.resolution_percentage = 100
    sc.render.film_transparent = True
    sc.render.image_settings.file_format = "PNG"
    sc.render.image_settings.color_mode = "RGBA"
    sc.render.image_settings.color_depth = "8"
    try:
        sc.view_settings.view_transform = "AgX"
    except Exception:
        pass
    dist = size * 2.1 * 0.95            # the QC hero view, 5% closer. At 0.80 the tower filled 93% of the square and the
                                       # plinth's near corner sat on the bottom edge (Evidence/art/HudThumbs*): the
                                       # base's diagonal is the largest dimension and perspective pushes it lower still.
    # Aimed a little below the middle, so that the plinth has air under it in the square.
    loc = focus + Vector((dist * 0.62, -dist * 0.78, dist * 0.50))
    cam = bs_render._cam("BS_QC_Cam_thumb", loc, focus - Vector((0, 0, size * 0.05)), 38)
    sc.camera = cam
    os.makedirs(OUT_DIR, exist_ok=True)
    os.makedirs(EVID, exist_ok=True)
    out = os.path.join(OUT_DIR, prefix + guard_id + ".png")
    sc.render.filepath = out
    bpy.ops.render.render(write_still=True)
    evid = evidence or EVID
    os.makedirs(evid, exist_ok=True)
    shutil.copyfile(out, os.path.join(evid, prefix + guard_id + ".png"))
    print("[THUMB] %s -> %s  size=%.2f m meshes=%d" % (name, out, size, len(objs)))


def main():
    if os.path.isdir(EVID) and any(f.lower().endswith(".png") for f in os.listdir(EVID)):
        raise SystemExit("refuse: " + EVID + " already holds a PNG; evidence folders are write-once")
    for name, guard_id in TOWERS:
        render(name, guard_id)


if __name__ == "__main__":
    main()
