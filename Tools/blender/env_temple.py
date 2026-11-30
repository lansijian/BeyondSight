"""ENV_Temple: the boss temple that stands on TempleStage (top y = 8, x +-13, z z0-3 .. z0+11, z0 = M lane start).

Authored in Unity world metres through env_temple_lib (Unity coordinates, mapped to Blender at vertex creation).
Objects:
  Temple       plinth, hall body, colonnade, hip roof, two front pavilions
  GateRing     vertical bronze and gold ring behind the hall (16 m outer diameter), with two stone feet
  RingGlow     jade inner ring inside the gate opening (BS_JadeGlow; animate in Unity)
  Boss_Anchor  empty in front of the gate, for the boss spawn and telegraph

Exports Resources/Models/Env/ENV_Temple.fbx, saves ArtSource/Blender/ENV_Temple.blend, renders QC to Evidence/art/ENV_Temple/.
Run: D:\\blender\\blender.exe -b --factory-startup --python Tools/blender/env_temple.py
"""
import json
import os
import sys

ROOT = os.environ.get("BS_ROOT") or os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
os.environ["BS_ROOT"] = ROOT
sys.path.insert(0, os.path.join(ROOT, "Tools", "blender"))

import bpy
import env_temple_lib as T
import bs_export

YT = 8.0                                   # TempleStage top
J = json.load(open(os.path.join(ROOT, "AssetManifest", "world_layout.json"), encoding="utf-8"))
Z0 = J["lanes"]["M"]["points_xyz"][0][2]   # stage back-to-front origin, same as env_islands.py
ZH = Z0 + 7.3                              # hall centre
ZG = Z0 + 11.0                             # gate ring plane (back edge of the stage)
RING_Y = 16.2                              # ring centre: outer radius 8.2 puts the lowest point on TempleStage top (y 8.0)
FBX = os.path.join(ROOT, "UnityProject", "Assets", "_Game", "Resources", "Models", "Env", "ENV_Temple.fbx")
BLEND = os.path.join(ROOT, "ArtSource", "Blender", "ENV_Temple.blend")


def build_temple():
    m = T.MB("Temple")
    # two-step plinth on the stage
    T.box_b(m, 0.0, YT, ZH, 22.0, 0.8, 6.8, "BS_StoneBase", top="BS_Stone")
    T.box_b(m, 0.0, YT + 0.8, ZH, 18.4, 1.4, 5.6, "BS_Stone", top="BS_StoneTrim")
    # hall body with gold frieze band
    T.box_b(m, 0.0, YT + 2.2, ZH, 14.0, 5.4, 4.8, "BS_Stone", top="BS_StoneTrim")
    T.box_b(m, 0.0, 14.75, ZH, 14.2, 0.3, 4.9, "BS_Gold")
    # central door panel (dark metal, proud of the wall by 6 cm)
    T.box(m, (0.0, 12.6, ZH - 2.42), (1.8, 3.6, 0.12), "BS_DarkMetal")
    # colonnade on the front face, six columns with gold capitals
    for x in (-6.0, -3.6, -1.2, 1.2, 3.6, 6.0):
        T.cyl(m, (x, YT + 2.2, ZH - 2.9), 0.36, 0.30, 5.0, 16, "BS_Stone", top="BS_StoneTrim")
        T.box_b(m, x, YT + 7.2, ZH - 2.9, 0.95, 0.4, 0.95, "BS_Gold")
    # hip roof: eave at 15.9 m, ridge at 18.7 m. Smooth normals: the sampled roof grid shades as a zigzag when flat.
    m.sm = True
    T.hip_roof(m, (0.0, 0.0, ZH), 7.6, 3.2, 3.0, 1.2, 2.8, 0.5, 15.9, 0.5,
               "BS_RoofTile", "BS_DarkMetal", "BS_Gold")
    m.sm = False
    T.cyl(m, (0.0, 18.5, ZH), 0.22, 0.0, 1.3, 12, "BS_Gold")
    # two pavilions in front of the hall, x = +-9.4
    zc = Z0 + 0.4
    for x in (-9.4, 9.4):
        T.box_b(m, x, YT, zc, 3.6, 0.5, 3.6, "BS_StoneBase", top="BS_Stone")
        for dx in (-1.2, 1.2):
            for dz in (-1.2, 1.2):
                T.cyl(m, (x + dx, YT + 0.5, zc + dz), 0.16, 0.14, 2.8, 10, "BS_Bronze")
        m.sm = True
        T.hip_roof(m, (x, 0.0, zc), 2.3, 2.3, 0.6, 0.6, 1.0, 0.2, YT + 3.3, 0.3,
                   "BS_RoofTile", "BS_DarkMetal", "BS_Gold")
        m.sm = False
        T.cyl(m, (x, YT + 4.3, zc), 0.12, 0.0, 0.6, 8, "BS_Gold")
    return m.finish()


def build_gate():
    m = T.MB("GateRing")
    m.sm = True
    C = (0.0, RING_Y, ZG)
    # bar profile in (r, d): radial 7.2..8.0 m, depth +-0.4 m; gold front face (d = -0.4)
    prof = [(7.0, -0.5), (8.2, -0.5), (8.2, 0.5), (7.0, 0.5)]
    T.arc_sweep(m, C, prof, ["BS_Gold", "BS_Bronze", "BS_Bronze", "BS_Bronze"], 0.0, 360.0, 96)
    m.sm = False
    # stone feet under the ring, hidden behind the hall base
    T.box_b(m, -5.5, YT, ZG - 1.0, 1.6, 3.4, 2.0, "BS_StoneBase", top="BS_Stone")
    T.box_b(m, 5.5, YT, ZG - 1.0, 1.6, 3.4, 2.0, "BS_StoneBase", top="BS_Stone")
    return m.finish()


def build_glow():
    m = T.MB("RingGlow")
    m.sm = True
    C = (0.0, RING_Y, ZG)
    prof = [(6.2, -0.12), (6.5, -0.12), (6.5, 0.12), (6.2, 0.12)]
    T.arc_sweep(m, C, prof, ["BS_JadeGlow"] * 4, 0.0, 360.0, 96)
    return m.finish()


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bs_export.setup_scene_units()
    objs = [build_temple(), build_gate(), build_glow()]
    anchor = T.empty("Boss_Anchor", (0.0, YT, Z0 + 2.0), size=0.6)
    objs.append(anchor)
    for ob in objs:
        if ob.type == "MESH":
            print("[ENV_Temple] %-12s tris=%d" % (ob.name, T.tris(ob)))
    os.makedirs(os.path.dirname(FBX), exist_ok=True)
    os.makedirs(os.path.dirname(BLEND), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=BLEND)
    bs_export.export_fbx(FBX, objects=objs)
    print("[ENV_Temple] exported", FBX)

    # QC only: stage proxy (not exported) so the temple reads in its real context
    stage = T.MB("QC_Stage")
    T.box_b(stage, 0.0, 0.0, Z0 + 4.0, 26.0, YT, 14.0, "BS_StoneBase", top="BS_Stone")
    stage.finish()
    T.qc_world(sky=0.9, sun=3.4)
    game = T.qc_cam("QC_GameCam", T.GAME_CAM, T.GAME_AIM, fov_v=44.0)
    T.qc_render(os.path.join(T.EVID, "ENV_Temple", "temple_gamecam.jpg"), game, res=(1280, 720))
    hero = T.qc_cam("QC_HeroCam", (-16.0, 15.0, Z0 - 12.0), (0.0, 12.0, ZG - 6.0), fov_v=40.0)
    T.qc_render(os.path.join(T.EVID, "ENV_Temple", "temple_hero.jpg"), hero, res=(1280, 720))


if __name__ == "__main__":
    main()
