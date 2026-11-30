"""Large-scale stains over the stone pavers (2026-11-26): one own, tileable "detail" map per texture set.

Why: every stone surface was one tiling texture, so the plaza, the wings and the stage repeated every 2.4 m with no
variation at any larger scale (Docs/VERIFICATION_LOG.md 9.30: the stone read as one even tone over whole platforms).
URP/Lit has a slot for exactly this: a detail albedo map laid over the base with its own, much larger tiling and
multiplied by two, so a value of 0.5 changes nothing and darker or lighter values stain the pavers. The map is
brought in as LINEAR data (ArtImportPostprocessor, suffix _Detail), or 0.5 would not be neutral in a linear project.

The picture is made here out of arithmetic only: the project's own work, no file downloaded, no licence to obtain.
It is registered in ThirdParty/LICENSE_REGISTER.csv.

Output: UnityProject/Assets/_Game/Art/Textures/<Set>/<Set>_Detail.png (512 x 512, RGB).
Run:    python Tools/py/make_stone_detail.py [--set Tiles143]
"""
import argparse
import math
import os

import numpy as np
from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
DST = os.path.join(ROOT, "UnityProject", "Assets", "_Game", "Art", "Textures")
SIZE = 512


def periodic_value_noise(n, px, py, seed):
    """Value noise on an n x n grid over a lattice of px by py cells that repeats: the picture tiles.

    px and py differ for a noise stretched along one axis (streaks).
    """
    rng = np.random.RandomState(seed)
    lattice = rng.rand(py, px)

    def axis(p):
        t = np.arange(n) * (p / n)
        i0 = np.floor(t).astype(int) % p
        f = t - np.floor(t)
        return i0, (i0 + 1) % p, f * f * (3.0 - 2.0 * f)

    x0, x1, fx = axis(px)
    y0, y1, fy = axis(py)
    a = lattice[np.ix_(y0, x0)]
    b = lattice[np.ix_(y0, x1)]
    c = lattice[np.ix_(y1, x0)]
    d = lattice[np.ix_(y1, x1)]
    top = a + (b - a) * fx[None, :]
    bottom = c + (d - c) * fx[None, :]
    return top + (bottom - top) * fy[:, None]


def fbm(n, px, py, octaves, seed):
    """Sum of value noises at doubling periods, each about half the weight of the one before; 0..1, mean near 0.5."""
    total = np.zeros((n, n))
    weight, norm = 1.0, 0.0
    for o in range(octaves):
        total += weight * periodic_value_noise(n, px * 2 ** o, py * 2 ** o, seed + 101 * o)
        norm += weight
        weight *= 0.5
    return total / norm


def make(n=SIZE):
    """The picture: 0.5 everywhere, stained darker and lighter by four kinds of noise. Every layer tiles."""
    neutral = 0.5
    # Broad blotches (a third of the tile and down): the weathering of a whole platform.
    broad = fbm(n, 3, 3, 4, seed=7) - 0.5
    # Rain streaks and the drag of feet: cells 16 times longer along one axis than across it.
    streak = fbm(n, 32, 2, 3, seed=19) - 0.5
    grain = fbm(n, 48, 48, 2, seed=31) - 0.5
    value = neutral + 0.20 * broad + 0.07 * streak + 0.03 * grain
    # A faint warm/cool drift with the blotches: stone from one quarry is not one hue.
    warm = 0.024 * (fbm(n, 2, 2, 2, seed=43) - 0.5)
    rgb = np.stack([value + warm, value, value - warm], axis=-1)
    return np.clip(rgb, 0.0, 1.0)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--set", default="Tiles143")
    a = ap.parse_args()
    out_dir = os.path.join(DST, a.set)
    os.makedirs(out_dir, exist_ok=True)
    rgb = make()
    img = Image.fromarray((rgb * 255.0 + 0.5).astype(np.uint8), "RGB")
    path = os.path.join(out_dir, a.set + "_Detail.png")
    img.save(path)
    v = rgb[..., 1]
    print("wrote", path)
    print("detail multiplier (x2 over the base): min %.2f  mean %.2f  max %.2f  (1.00 is neutral)" % (2.0 * v.min(), 2.0 * v.mean(), 2.0 * v.max()))


if __name__ == "__main__":
    main()
