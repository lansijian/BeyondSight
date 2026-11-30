"""Clean platform outlines for the wing islands (no self-intersections on tight bends).

Signed-distance field of the lane polyline portion that lies on the plateau, minus a margin, smoothed, then the
zero contour (skimage.measure.find_contours). The far end (stair side) is cut flat, perpendicular to the lane.
Writes AssetManifest/env_outlines.json  { "L": [[x,z],...], "R": [...] }  in Unity world metres, consumed by
Tools/blender/env_islands.py.   Run with D:\\miniconda\\python.exe (needs numpy, scipy, scikit-image).
"""
import json, math, os
import numpy as np
from scipy.ndimage import gaussian_filter
from skimage import measure

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
J = json.load(open(os.path.join(ROOT, "AssetManifest", "world_layout.json"), encoding="utf-8"))
RES = 0.1
MARGIN = 4.0


def seg_dist(gx, gz, a, b):
    ax, az = a; bx, bz = b
    dx, dz = bx - ax, bz - az
    l2 = dx * dx + dz * dz or 1e-9
    t = np.clip(((gx - ax) * dx + (gz - az) * dz) / l2, 0, 1)
    px, pz = ax + t * dx, az + t * dz
    return np.hypot(gx - px, gz - pz)


def outline(lane, margin, s_end, pads=(), cut_extra=0.25):
    """`pads` = [((x, z), radius), ...]: guard pads that stand on this wing (2026-11-27). A disc round each is part
    of the island, so that a pad never overhangs the edge: the stair of L and R starts nearer the spawn since the
    inner gates moved, and the band round the lane no longer reached the pad beside it."""
    pts = [(p[0], p[2]) for p, s in zip(lane["points_xyz"], lane["arc_m"]) if s <= s_end]
    P = np.array(pts)
    x0, x1 = P[:, 0].min() - margin - 2, P[:, 0].max() + margin + 2
    z0, z1 = P[:, 1].min() - margin - 2, P[:, 1].max() + margin + 2
    for (px, pz), r in pads:
        x0, x1 = min(x0, px - r - 2), max(x1, px + r + 2)
        z0, z1 = min(z0, pz - r - 2), max(z1, pz + r + 2)
    xs = np.arange(x0, x1, RES); zs = np.arange(z0, z1, RES)
    gx, gz = np.meshgrid(xs, zs)
    d = np.full(gx.shape, 1e9)
    for a, b in zip(pts[:-1], pts[1:]):
        d = np.minimum(d, seg_dist(gx, gz, a, b))
    sdf = d - margin
    # flat cut perpendicular to the lane at the stair end
    e = np.array(pts[-1]); t = np.array(pts[-1]) - np.array(pts[-4]); t /= np.linalg.norm(t)
    sdf = np.maximum(sdf, (gx - e[0]) * t[0] + (gz - e[1]) * t[1] - cut_extra)
    for (px, pz), r in pads:
        sdf = np.minimum(sdf, np.hypot(gx - px, gz - pz) - r)
    sdf = gaussian_filter(sdf, 3.0)
    cs = measure.find_contours(sdf, 0.0)
    c = max(cs, key=len)
    c = measure.approximate_polygon(c, 0.05)
    poly = [[round(float(x0 + col * RES), 3), round(float(z0 + row * RES), 3)] for row, col in c[:-1]]
    return poly


def main():
    out = {}
    for name in "LR":
        lane = J["lanes"][name]
        flat = lane["segments"][0]
        # the pads that stand at the wing's height (6 m) on this side of the field; 3.3 m holds a pad of 1.9 m round
        pads = [((sl["pos_xyz"][0], sl["pos_xyz"][2]), 3.3) for sl in J["slots"]
                if abs(sl["pos_xyz"][1] - flat["h0"]) < 0.01 and (sl["pos_xyz"][0] < 0) == (name == "L")]
        out[name] = outline(lane, MARGIN, flat["s1_m"], pads)
        P = np.array(out[name])
        print(name, "points", len(P), "x %.1f..%.1f z %.1f..%.1f" % (P[:, 0].min(), P[:, 0].max(), P[:, 1].min(), P[:, 1].max()), "pads", len(pads))
    json.dump(out, open(os.path.join(ROOT, "AssetManifest", "env_outlines.json"), "w"), indent=0)


if __name__ == "__main__":
    main()
