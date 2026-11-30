"""Preview of the pine on its own (Tools/blender/pine_lib.py). No game asset is written.

Renders, into Evidence/art/<BS_PINE_EVIDENCE>/:
  pine_34.jpg      three pines from the game camera's direction and pitch, close
  pine_side.jpg    the same from the side: the silhouette
  pine_far.jpg     one pine from 100 m with the game camera's lens: how large it is in a 1600x900 game frame
Evidence folders are write-once: pass a new BS_PINE_EVIDENCE for a new pass.
Run (background):
  set BS_PINE_EVIDENCE=PineStudy01
  D:\\blender\\blender.exe -b --factory-startup --python-exit-code 1 --python Tools/blender/pine_preview.py
"""
import math
import os
import sys

ROOT = os.environ.get("BS_ROOT") or os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
os.environ["BS_ROOT"] = ROOT
sys.path.insert(0, os.path.join(ROOT, "Tools", "blender"))

import bpy
import env_temple_lib as T
import bs_export
import pine_lib

_ev = os.environ.get("BS_PINE_EVIDENCE") or "PineStudy"
EVID = os.path.join(ROOT, "Evidence", "art", _ev)


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bs_export.setup_scene_units()
    ground = T.MB("QC_Ground")
    T.cyl(ground, (0.0, -0.4, 0.0), 16.0, 15.0, 0.4, 24, "BS_Rock", top="BS_StoneField")
    ground.finish()
    m = T.MB("QC_Pines", smooth=False)
    pine_lib.pine(m, (-5.5, 0.0, 0.0), 9.0, 3, lean=(1.6, 0.4), crown=1.0)
    pine_lib.pine(m, (1.0, 0.0, 2.0), 6.0, 7, lean=(-0.9, 0.5), crown=1.1)
    pine_lib.pine(m, (5.5, 0.0, -1.5), 4.0, 11, lean=(0.5, -0.6), crown=1.15, n=8, tiers=4)
    pines = m.finish()
    print("[PINE] tris=%d" % T.tris(pines))

    T.qc_world(sky=0.6, sun=2.2)
    pitch = 32.0                       # the game camera looks down 32 degrees
    dist, h = 26.0, 3.5
    close = T.qc_cam("QC_Close", (6.0, h + dist * math.sin(math.radians(pitch)), -dist * math.cos(math.radians(pitch))), (0.0, h, 0.5), fov_v=40.0)
    T.qc_render(os.path.join(EVID, "pine_34.jpg"), close, res=(1280, 720))
    side = T.qc_cam("QC_Side", (0.0, 5.0, -30.0), (0.0, 5.0, 0.0), fov_v=40.0)
    T.qc_render(os.path.join(EVID, "pine_side.jpg"), side, res=(1280, 720))
    far = T.qc_cam("QC_Far", (0.0, 28.0, -100.0), (0.0, 10.0, 0.0), fov_v=46.0)
    T.qc_render(os.path.join(EVID, "pine_far.jpg"), far, res=(1600, 900))
    open(os.path.join(EVID, "qc.txt"), "w", encoding="utf-8").write(
        "[QC] Blender preview, not a game frame. Three pines (9 m, 6 m, 4 m) on a stand-in ground.\n"
        "pine_34.jpg: from the game camera's direction and pitch (32 degrees), 26 m away.\n"
        "pine_side.jpg: from the side.\n"
        "pine_far.jpg: from 100 m with the game camera's lens (46 degrees over 900 pixels): the pines' share of a game frame.\n"
        "tris=%d\n" % T.tris(pines))


if __name__ == "__main__":
    main()
