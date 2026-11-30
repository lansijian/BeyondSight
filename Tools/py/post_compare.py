"""Compare captures of the same shot against a baseline capture.

    python Tools\\py\\post_compare.py <baseline folder> <folder> [<folder> ...]

Folders are names under Evidence/ (or absolute paths); each holds <shot>.png
(default shot "overview"). The HUD is drawn after post-processing, so the
numbers are taken from a crop of the scene only (default: rows 240-780,
cols 30-1360 of a 1600x900 frame: under the top panels, left of the info
panel, above the bottom band). Set BS_POST_CROP=r0,r1,c0,c1 to change it.

Printed per folder:
  luma percentiles (0-255, stored sRGB values) and clipped-white share
  median stored luma per baseline-luma bin  (how the tones are remapped)
  mean linear-light ratio vs baseline for the darkest 5%, the middle 10%
  and the brightest 10% of the baseline pixels
Numbers are only comparable between captures of the same shot, camera and
scene state.
"""
import glob
import os
import sys

import numpy as np
from PIL import Image

SHOT = os.environ.get("BS_POST_SHOT", "overview")
CROP = os.environ.get("BS_POST_CROP", "240,780,30,1360")
R, G, B = 0.2126, 0.7152, 0.0722


def folder(path):
    if os.path.isdir(path):
        return path
    cand = os.path.join(os.getcwd(), "Evidence", path)
    if os.path.isdir(cand):
        return cand
    raise SystemExit("not a folder: " + path)


def load(path):
    p = os.path.join(path, SHOT + ".png")
    if not os.path.isfile(p):
        p = os.path.join(path, SHOT + ".jpg")
    a = np.asarray(Image.open(p).convert("RGB")).astype(np.float64) / 255.0
    r0, r1, c0, c1 = [int(v) for v in CROP.split(",")]
    return a, a[r0:r1, c0:c1]


def luma(a):
    return R * a[..., 0] + G * a[..., 1] + B * a[..., 2]


def to_linear(s):
    return np.where(s <= 0.04045, s / 12.92, np.power((np.maximum(s, 0.0) + 0.055) / 1.055, 2.4))


def lin_luma(a):
    return luma(to_linear(a))


def main(argv):
    if len(argv) < 2:
        print(__doc__)
        return 2
    base = folder(argv[0])
    bcrop_all, bcrop = load(base)
    bl = luma(bcrop)
    dark = bl < np.percentile(bl, 5)
    mid = (bl > np.percentile(bl, 45)) & (bl < np.percentile(bl, 55))
    top = bl > np.percentile(bl, 90)
    b_lin = lin_luma(bcrop)
    bins = np.arange(0.12, 0.84, 0.06)
    print("baseline: %s   shot=%s   crop rows/cols=%s   size=%dx%d" % (
        os.path.basename(base), SHOT, CROP, bcrop.shape[1], bcrop.shape[0]))
    print("%-24s %s" % ("", "  p1   p5  p25  p50  p75  p95  p99   white   |diff|   lin ratio dark/mid/top"))
    order = []
    rows_out = []
    for name in [os.path.basename(base.rstrip("\\/"))] + argv[1:]:
        p = folder(name)
        order.append((os.path.basename(p.rstrip("\\/")), p))
    for name, p in order:
        _, c = load(p)
        l = luma(c)
        clip = (c.min(axis=2) >= 250 / 255.0).mean() * 100
        diff = np.abs(c - bcrop).mean() * 255
        cl = lin_luma(c)
        ratio = [cl[m].mean() / b_lin[m].mean() for m in (dark, mid, top)]
        row = (name, [int(round(np.percentile(l, q) * 255)) for q in (1, 5, 25, 50, 75, 95, 99)],
                clip, diff, ratio)
        rows_out.append(row)
        print("%-24s %s  %5.2f%%  %6.2f   %5.2f / %5.2f / %5.2f" % (
            name, " ".join("%4d" % v for v in row[1]), clip, diff, ratio[0], ratio[1], ratio[2]))
    def per_bin(values):
        out = []
        for b in bins[:-1]:
            m = (bl >= b) & (bl < b + 0.06)
            out.append("%4d" % (int(round(np.median(values[m]) * 255)) if m.sum() > 3000 else -1))
        return out

    print("\nmedian stored luma (0-255) per baseline-luma bin (a per-pixel curve is monotonic here):")
    curves = [per_bin(luma(c)) for _, c in (load(p) for _, p in order)]
    for (name, _), cur in zip(order, curves):
        print("%-24s %s" % (name, " ".join(cur)))

    # Material patches: is the palette itself moved? (mean colour, HSV saturation and hue of the linear-light mean)
    patches = os.environ.get("BS_POST_PATCHES", DEFAULT_PATCHES)
    if SHOT == "overview" and patches and bcrop_all.shape[0] >= 900:
        specs = []
        for item in patches.split(";"):
            n, r = item.split(":")
            r0, r1, c0, c1 = [int(v) for v in r.split(",")]
            specs.append((n, slice(r0, r1), slice(c0, c1)))
        print("\nmaterial patches (1600x900 overview camera): stored RGB / HSV saturation % / hue deg, in linear light")
        for name, p in order:
            a = load(p)[0]
            cells = []
            for n, rs, cs in specs:
                lin = to_linear(a[rs, cs]).reshape(-1, 3).mean(axis=0)
                mx, mn = lin.max(), lin.min()
                hue = 0.0 if mx <= mn else (60 * ((lin[1] - lin[2]) / (mx - mn)) % 360 if lin.argmax() == 0 else
                                            60 * (2 + (lin[2] - lin[0]) / (mx - mn)) if lin.argmax() == 1 else
                                            60 * (4 + (lin[0] - lin[1]) / (mx - mn)))
                sat = 0.0 if mx <= 0 else 100.0 * (mx - mn) / mx
                stored = a[rs, cs].reshape(-1, 3).mean(axis=0) * 255
                cells.append("%s(%3d,%3d,%3d s%4.1f h%5.1f)" % (n, stored[0], stored[1], stored[2], sat, hue))
            print("%-24s %s" % (name, "  ".join(cells)))
    return 0


# name:rows,cols in a 1600x900 "overview" capture of the default camera (start of a battle, nothing deployed).
# Positions were read off a labelled grid of the baseline frame (Evidence/art/PostQ02_Q23/PostR_patch_check2.jpg).
# paving = sunlit plaza stone right of the middle gate; bronze = the top beam of the middle rift gate;
# cloud = the cloud floor at the left; rock = the shaded cliff side between the left stair and the centre stair;
# far = a blue-grey far rock slab right of the temple.
DEFAULT_PATCHES = "paving:730,788,915,990;bronze:582,606,775,885;cloud:330,380,40,180;rock:515,580,635,710;far:110,170,1250,1330"


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
