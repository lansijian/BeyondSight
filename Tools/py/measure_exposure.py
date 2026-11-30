"""Exposure read-out for a capture: near-black and clipped-white fractions.

    D:\\miniconda\\python.exe Tools\\py\\measure_exposure.py <image.png> [<image.png> ...]

    near-black  = share of pixels whose max(R,G,B) is below 16/255 (metals with nothing to reflect)
    clipped-white = share of pixels whose min(R,G,B) is at or above 250/255 (blown-out surfaces)
Also prints luminance percentiles, so two captures can be compared without looking at them.
Numbers are only comparable between images of the same scene and camera.
"""
import os
import sys
import time

import numpy as np
from PIL import Image

NEAR_BLACK = 16
CLIPPED = 250


def measure(path):
    src = Image.open(path)
    a = np.asarray(src.convert("RGB")).astype(np.float32)
    mx = a.max(axis=2)
    mn = a.min(axis=2)
    lum = 0.2126 * a[..., 0] + 0.7152 * a[..., 1] + 0.0722 * a[..., 2]
    total = mx.size
    stamp = time.strftime("%Y-%m-%d %H:%M:%S", time.localtime(os.path.getmtime(path)))
    print("%s  %dx%d  file time %s" % (path, src.size[0], src.size[1], stamp))
    print("  near-black (maxRGB<%d): %.2f%%   clipped-white (minRGB>=%d): %.2f%%" % (
        NEAR_BLACK, 100.0 * (mx < NEAR_BLACK).sum() / total, CLIPPED, 100.0 * (mn >= CLIPPED).sum() / total))
    print("  luminance mean %.1f  p1 %.1f  p5 %.1f  median %.1f  p95 %.1f  p99 %.1f" % (
        lum.mean(), np.percentile(lum, 1), np.percentile(lum, 5), np.median(lum),
        np.percentile(lum, 95), np.percentile(lum, 99)))


if __name__ == "__main__":
    for p in sys.argv[1:]:
        measure(p)
