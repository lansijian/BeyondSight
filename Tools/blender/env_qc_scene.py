"""Whole-environment QC render: the four ENV_*.blend modules together, from the game cameras.

A Blender render is only a preview for iterating on the sources. Art is judged in the Unity Player. This one exists
so that the composition (what fills the frame beside and behind the field) can be checked in seconds, without a
Unity build. It has none of the Player's fog, grading or sky: far things look harder here than they do in the game.

Cameras are the Player's own poses (BootEntry.Pose): A is the default, B the one put forward for decision 20.

Run: D:\\blender\\blender.exe -b --factory-startup --python-exit-code 1 --python Tools/blender/env_qc_scene.py -- <FolderName> [cams]
  FolderName  a new folder under Evidence/art/ (it must not hold an image yet: evidence is write-once)
  cams        optional: "A", "B" or "AB" (default AB)
"""
import os
import sys

ROOT = os.environ.get("BS_ROOT") or os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
os.environ["BS_ROOT"] = ROOT
sys.path.insert(0, os.path.join(ROOT, "Tools", "blender"))

import bpy  # noqa: E402
import bs_export  # noqa: E402
import env_temple_lib as T  # noqa: E402

MODULES = ("ENV_Islands", "ENV_Roads", "ENV_Temple", "ENV_Far")
CAMS = {
    "A": ((0.0, 19.0, -33.0), (0.0, 3.5, 5.0)),     # the Player's default camera
    "B": ((0.0, 27.0, -31.0), (0.0, 2.0, 12.0)),    # proposed camera (-bsProposed), OPEN_DECISIONS item 20
}


def main():
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    if not args:
        raise SystemExit("usage: ... -- <EvidenceFolderName> [A|B|AB]")
    evid = os.path.join(ROOT, "Evidence", "art", args[0])
    os.makedirs(evid, exist_ok=True)
    if any(f.lower().endswith((".jpg", ".jpeg", ".png")) for f in os.listdir(evid)):
        raise SystemExit("refuse: " + evid + " already holds an image; evidence folders are write-once")
    which = args[1] if len(args) > 1 else "AB"

    bpy.ops.wm.read_factory_settings(use_empty=True)
    bs_export.setup_scene_units()
    tris = 0
    for mod in MODULES:
        path = os.path.join(T.BLEND_DIR, mod + ".blend")
        with bpy.data.libraries.load(path, link=False) as (src, dst):
            dst.objects = [n for n in src.objects if not n.startswith("QC_")]
        n = 0
        for ob in dst.objects:
            if ob is None:
                continue
            bpy.context.scene.collection.objects.link(ob)
            if ob.type == "MESH":
                n += 1
                tris += T.tris(ob)
        print("[QC] %-12s meshes=%d" % (mod, n))
    print("[QC] total tris=%d" % tris)

    T.qc_world(sky=0.9, sun=3.4)
    # The QC world is brighter than the game: without this the stone has no shading left to read (EnvQc01_before).
    bpy.context.scene.view_settings.exposure = -1.7
    for key in which:
        loc, aim = CAMS[key]
        cam = T.qc_cam("QC_Cam" + key, loc, aim, fov_v=46.0)
        T.qc_render(os.path.join(evid, "qc_cam%s.jpg" % key), cam, res=(1600, 900))
    with open(os.path.join(evid, "qc.txt"), "w", encoding="utf-8") as f:
        f.write("Whole-environment Blender QC render. A PREVIEW OF THE SOURCES, NOT GAME EVIDENCE: no Unity, no fog, "
                "no grading, no sky, no units, no HUD.\nmodules: " + ", ".join(MODULES) + "\ntris: %d\n" % tris +
                "cameras: " + ", ".join("%s %s -> %s fov 46" % (k, CAMS[k][0], CAMS[k][1]) for k in which) + "\n")


if __name__ == "__main__":
    main()
