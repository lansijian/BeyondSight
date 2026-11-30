"""Pictures for the upgrade cards' medallions (2026-11-28): the rift gate and the core machine, rendered as the tower
thumbnails are (hud_thumbs.render: the model's own .blend, a three-quarter view, a transparent background, 320 px).
The three towers' thumbnails (TWR_*.png) are used as they are. Writes
UnityProject/Assets/_Game/Resources/Sprites/Hud/UPG_gate.png and UPG_core.png, and a copy of each to
Evidence/art/HudThumbsUpg/ (write-once: the folder must not hold a PNG yet).
Run: D:\\blender\\blender.exe -b --factory-startup --python-exit-code 1 --python Tools/blender/hud_thumbs_upg.py
"""
import os
import sys

ROOT = os.environ.get("BS_ROOT") or os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
os.environ["BS_ROOT"] = ROOT
sys.path.insert(0, os.path.join(ROOT, "Tools", "blender"))

import hud_thumbs  # noqa: E402

PICTURES = [("PRP_RiftGate", "gate"), ("PRP_CoreMachine", "core")]
EVID = os.path.join(ROOT, "Evidence", "art", "HudThumbsUpg")


def main():
    if os.path.isdir(EVID) and any(f.lower().endswith(".png") for f in os.listdir(EVID)):
        raise SystemExit("refuse: " + EVID + " already holds a PNG; evidence folders are write-once")
    for name, key in PICTURES:
        hud_thumbs.render(name, key, "UPG_", EVID)


if __name__ == "__main__":
    main()
