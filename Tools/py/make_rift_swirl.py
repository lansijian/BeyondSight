"""Rift gate swirl layers: two RGBA pictures with spiral arms, made here (own work, no third-party material).

They are the flowing part of a rift gate. In the game each picture sits on its own disc and the discs turn in
opposite directions; brightness and speed follow the gate's state (RiftGateView.cs).

Writes UnityProject/Assets/_Game/Art/Textures/Rift/swirl_a.png and swirl_b.png (512 x 512, RGBA).
Colour is a pale cyan; alpha is the arm pattern, fading out at the rim (the bronze frame and the energy edge
ring finish the silhouette) and dimming a little in the very centre.
Run: python Tools/py/make_rift_swirl.py
"""
import math
import os

import numpy as np
from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
OUT = os.path.join(ROOT, "UnityProject", "Assets", "_Game", "Art", "Textures", "Rift")
SIZE = 512


def fbm(x, y, seed):
    """Smooth isotropic noise in roughly 0.3..1.3: a few sine waves of rising frequency and falling amplitude.
    Deliberately coarse: fine filaments turned into a comb pattern, which only reads as noise at the size a gate
    has in the game camera (first pass, 2026-11-25)."""
    rng = np.random.default_rng(seed)
    n = np.zeros_like(x)
    amp, total = 1.0, 0.0
    for k in range(4):
        f = 1.5 * (2.0 ** k)
        phi = rng.uniform(0.0, 2.0 * math.pi)
        n += amp * np.sin(f * (x * math.cos(phi) + y * math.sin(phi)) + rng.uniform(0.0, 2.0 * math.pi))
        total += amp
        amp *= 0.55
    return 0.8 + 0.5 * n / total


def smoothstep(e0, e1, v):
    t = np.clip((v - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def swirl(arms, twist, seed, gain, sharp):
    u = (np.arange(SIZE) + 0.5) / SIZE * 2.0 - 1.0
    x, y = np.meshgrid(u, -u)                      # image row 0 at the top
    r = np.hypot(x, y)
    theta = np.arctan2(y, x)
    phase = arms * theta + twist * np.log(r + 0.05)
    arm = 0.5 + 0.5 * np.cos(phase)
    arm = arm ** sharp
    grain = fbm(x * 1.6, y * 1.6, seed)
    rim = smoothstep(1.0, 0.93, r)                 # 0 at the rim
    core = 0.45 + 0.55 * smoothstep(0.0, 0.22, r)  # dimmer in the middle
    alpha = np.clip(arm * grain * rim * core * gain, 0.0, 1.0)
    base = np.array([0.52, 0.95, 1.0])
    hot = np.array([0.92, 1.0, 1.0])
    t = (arm * grain * rim)[..., None]
    rgb = base * (1.0 - 0.45 * t) + hot * (0.45 * t)
    return np.dstack([np.clip(rgb, 0.0, 1.0), alpha])


def main():
    os.makedirs(OUT, exist_ok=True)
    for name, args in (("swirl_a", (3, 4.6, 11, 1.5, 1.7)), ("swirl_b", (5, -3.4, 23, 1.2, 1.5))):
        # (arms, twist, seed, gain, sharp). The first pass (gain 1.0 / 0.85, sharp 2.4 / 2.0) drew arms so thin
        # that an open gate read as a bright rim on a flat disc (Evidence/art/RiftLook01_Q15).
        img = (swirl(*args) * 255.0 + 0.5).astype(np.uint8)
        path = os.path.join(OUT, name + ".png")
        Image.fromarray(img, "RGBA").save(path)
        print("[RIFT-SWIRL] %s %dx%d mean alpha %.3f" % (os.path.relpath(path, ROOT), SIZE, SIZE, img[..., 3].mean() / 255.0))


if __name__ == "__main__":
    main()
