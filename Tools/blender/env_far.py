"""ENV_Far: what surrounds the island (stratified rock masses, waterfall ribbons, cloud sea).

Authored in Unity world metres through env_temple_lib (Unity coordinates, mapped to Blender at vertex creation).
Objects:
  FarRock      stratified rock masses, all BS_FarRock (drawn by BeyondSight/FarRock since 2026-11-30: walls, shelves, lines):
                 PEAKS       the skyline behind the boss temple: tall at the sides, low behind the temple ring.
                             Since 2026-11-28 (Q156) each is a ragged peak (peak()): a pointed summit, shoulders,
                             gullies, uneven ledges. Until Q155 they were stacks of frustums (stratified()), which
                             read from the game camera as smooth regular cones; BS_FAR_OLDPEAKS=1 builds those again.
                 SIDE_ROCKS  masses beside the island, in place of the two flat islets that used to be there
               2026-11-26: both used to be vertical prisms with a narrower second tier, which read as grey slabs,
               and the islets were flat 34 m discs that showed as blank pale areas at both sides of the game view
               (Evidence/art/CompStudy01_Q34/REF01_vs_Q34.jpg).
  Waterfall    three translucent ribbons falling from the first ledges of three peaks to y = -12 (BS_Water)
  CloudSea     layered cloud banks: a ring around the island and two rows behind the plaza
  CloudFloor   one flat sheet 1.2 km across at y = -8 (BS_CloudSea). Without it the skybox's lower half shows as a
               flat blue-grey "sea" on every side of the island.
  NearCloud    small cloud clusters lying against the foot of the plaza, the wings and the temple stage
               (2026-11-26, build_near_cloud)
  Mist         thin veils (BS_Mist), tried for the same place on 2026-11-26 and no longer built (build_mist)

Exports Resources/Models/Env/ENV_Far.fbx, saves ArtSource/Blender/ENV_Far.blend, renders QC to Evidence/art/ENV_Far/
(or the folder named by BS_FAR_EVIDENCE: a bare name under Evidence/art/, or a path from the repository root;
evidence folders are write-once, so pass a new one for a new pass).
For the whole environment from the game cameras use Tools/blender/env_qc_scene.py.
Run: D:\\blender\\blender.exe -b --factory-startup --python-exit-code 1 --python Tools/blender/env_far.py
"""
import json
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

J = json.load(open(os.path.join(ROOT, "AssetManifest", "world_layout.json"), encoding="utf-8"))
Z0 = J["lanes"]["M"]["points_xyz"][0][2]
FBX = os.path.join(ROOT, "UnityProject", "Assets", "_Game", "Resources", "Models", "Env", "ENV_Far.fbx")
BLEND = os.path.join(ROOT, "ArtSource", "Blender", "ENV_Far.blend")
# BS_FAR_EVIDENCE names the QC folder. A bare name ("ENV_Far_r04") goes under Evidence/art/; a path is taken from
# the repository root. Given raw to the renderer it landed on the current drive's root (2026-11-25:
# C:\Evidence\art\ENV_Far_r02), and given as a bare name it landed in the repository root (2026-11-26: ENV_Far_r03,
# moved to Evidence/art/ by hand). Evidence folders are write-once: pass a new one for a new pass.
_ev = os.environ.get("BS_FAR_EVIDENCE") or "ENV_Far"
EVID = os.path.join(ROOT, _ev) if os.path.isabs(_ev) else os.path.join(ROOT, "Evidence", "art", _ev)

# The shading of the rock masses (2026-11-30): smooth on the walls, sharp where two faces meet at more than 30 degrees
# (the rims of the shelves), so that they read as rock in layers instead of a lattice of facets. BS_FAR_FLAT=1 builds
# them flat-shaded again, as until Q188. What colours them in the game is BeyondSight/FarRock
# (UnityProject/Assets/_Game/Resources/Shaders/BS_FarRock.shader): a wall colour, a shelf colour, a darker line every
# few metres of height.
FLAT_ROCK = os.environ.get("BS_FAR_FLAT") == "1"
ROCK_SMOOTH_ANGLE = None if FLAT_ROCK else 30.0


def stratified(m, cx, cz, r, tiers, seed, n=36, role="BS_FarRock", under=14.0):
    """A stratified rock mass, closed so the builder can orient it outward.

    tiers: (y_bot, y_top, r_bot, r_top) from the bottom up; radii are multiples of r. Each tier is a frustum with a
    slight belly, a little off-centre from the one below, so the mass steps in as it rises and every step leaves a
    ledge. The ring is jittered column by column (the same jitter all the way up) with three and five lobes, and
    each ring a little more, so the outline is a ragged silhouette and no tier side is one flat band. The top is a
    small cap; the underside tapers to a point `under` metres below the lowest tier.
    """
    cols = [(0.80 + 0.36 * T._h(k, seed, 11, seed), 2.0 * math.pi * k / n) for k in range(n)]

    def ring(y, scale, dx, dz, rg):
        pts = []
        for k, (jit, a) in enumerate(cols):
            lobe = 1.0 + 0.13 * math.sin(3.0 * a + 1.7 * seed) + 0.07 * math.sin(5.0 * a + 0.9 * seed)
            rr = r * scale * jit * lobe * (0.95 + 0.10 * T._h(k, seed, 31 + rg, seed))
            pts.append((cx + dx + math.cos(a) * rr, y, cz + dz + math.sin(a) * rr * 0.86))
        return pts

    rings, tops, foots = [], [], []
    rg = 0
    for i, (yb, yt, rb, rt) in enumerate(tiers):
        dx, dz = (0.0, 0.0) if i == 0 else (0.10 * r * (T._h(i, seed, 5, 9) - 0.5), 0.10 * r * (T._h(i, seed, 6, 9) - 0.5))
        rings.append(ring(yb, rb, dx, dz, rg)); rg += 1        # a tier's foot sits inside the top of the one below
        rings.append(ring((yb + yt) * 0.5, (rb + rt) * 0.515, dx, dz, rg)); rg += 1
        rings.append(ring(yt, rt, dx, dz, rg)); rg += 1
        foots.append(rings[-3])                                # kept for placing things on the ledges (the spires)
        tops.append(rings[-1])
    rings.insert(0, ring(tiers[0][0] - 0.45 * under, 0.5 * tiers[0][2], 0.0, 0.0, 99))
    top = rings[-1]
    pts = [(cx, tiers[0][0] - under, cz)] + [p for rg in rings for p in rg] + [tuple(sum(p[a] for p in top) / n for a in (0, 1, 2))]
    nr = len(rings)

    def idx(rg, k):
        return len(pts) - 1 if rg == nr else 1 + rg * n + (k % n)

    faces, roles = [], []
    for rg in range(nr):
        for k in range(n):
            faces.append((idx(rg, k), idx(rg, k + 1), idx(rg + 1, k + 1), idx(rg + 1, k)))
            roles.append(role)
    for k in range(n):
        faces.append((0, idx(0, k + 1), idx(0, k)))
        roles.append(role)
    m.solid(pts, faces, roles, ROCK_SMOOTH_ANGLE)
    return tops, foots


def peak(m, cx, cz, r, tiers, seed, n=48, role="BS_FarRock", under=14.0):
    """A far peak: one mass of rock with a ragged skyline (2026-11-28, Q156).

    Until now the skyline was made with stratified() alone: three or four frustums stacked with one outline all the
    way up, which from the game camera read as smooth regular cones (Evidence/Q155_arta/idle.png). A peak keeps
    the tier heights and the ledges (the waterfalls start on the first ledge of three of them) and changes the
    outline: the column jitter changes from ring to ring and grows with height; four lobes instead of two, the finer
    ones only higher up; the upper part is notched by gullies; every ring leans further off the centre and its
    heights are uneven; one side carries a shoulder below the summit; the top is a point, not a cap. The foot keeps
    to the old envelope (at most 1.2 r, and less towards the stage than before), which is where the waterfall
    sheets stand. h is the height in the mass, 0 at the foot and 1 at the top.
    """
    ph = [T._h(i, seed, 71, 5) * 6.2832 for i in range(6)]                # the phases of the lobes and the gullies
    shoulder_a = T._h(seed, 1, 72, 5) * 6.2832
    y_lo, y_hi = tiers[0][0], tiers[-1][1]
    lean_x = (T._h(seed, 2, 73, 5) - 0.5) * 0.5                            # where the summit stands, in r
    lean_z = (T._h(seed, 3, 74, 5) - 0.5) * 0.5

    def ring(y, scale, rg):
        h = max(0.0, min(1.0, (y - y_lo) / (y_hi - y_lo)))
        grow = 0.55 + 0.45 * h
        pts = []
        for k in range(n):
            a = 2.0 * math.pi * k / n
            jit = 1.0 + 0.24 * (T._h(k, seed, 41 + rg, seed) - 0.5) * (0.5 + 0.5 * h)
            lobe = (1.0 + 0.14 * math.sin(3.0 * a + ph[0]) * grow + 0.09 * math.sin(5.0 * a + ph[1]) * grow
                    + 0.06 * math.sin(9.0 * a + ph[2]) * h + 0.04 * math.sin(15.0 * a + ph[3]) * h)
            gully = 1.0 - 0.18 * h * abs(math.sin(6.5 * a + ph[4]))
            d = (a - shoulder_a + math.pi) % (2.0 * math.pi) - math.pi
            shoulder = 1.0 + 0.34 * math.exp(-(d / 0.75) ** 2) * math.exp(-((h - 0.42) / 0.20) ** 2)
            rr = r * scale * jit * lobe * gully * shoulder
            dy = 2.4 * (T._h(k, seed, 61 + rg, seed) - 0.5) * h
            pts.append((cx + lean_x * r * h + math.cos(a) * rr, y + dy, cz + lean_z * r * h + math.sin(a) * rr * 0.86))
        return pts

    rings, tops, foots = [], [], []
    rg = 0
    for (yb, yt, rb, rt) in tiers:
        rings.append(ring(yb, rb, rg)); rg += 1                           # a tier's foot sits inside the top of the one below
        rings.append(ring((yb + yt) * 0.5, (rb + rt) * 0.515, rg)); rg += 1
        rings.append(ring(yt, rt, rg)); rg += 1
        foots.append(rings[-3])
        tops.append(rings[-1])
    rings.insert(0, ring(y_lo - 0.45 * under, 0.5 * tiers[0][2], 99))
    top = rings[-1]
    summit = tuple(sum(p[a] for p in top) / n for a in (0, 1, 2))
    pts = [(cx, y_lo - under, cz)] + [p for rg in rings for p in rg] + [(summit[0], summit[1] + 0.22 * r, summit[2])]
    nr = len(rings)

    def idx(rg, k):
        return len(pts) - 1 if rg == nr else 1 + rg * n + (k % n)

    faces, roles = [], []
    for rg in range(nr):
        for k in range(n):
            faces.append((idx(rg, k), idx(rg, k + 1), idx(rg + 1, k + 1), idx(rg + 1, k)))
            roles.append(role)
    for k in range(n):
        faces.append((0, idx(0, k + 1), idx(0, k)))
        roles.append(role)
    m.solid(pts, faces, roles, ROCK_SMOOTH_ANGLE)
    return tops, foots


# (cx, cz offset from Z0, r, tiers, seed). Z0 is the M lane start, 16 m behind the core. The skyline is tall at
# both sides and low behind the temple's ring, so that the ring stays the focal point (REF01). Each tier of a mass
# steps in to about three quarters of the one below, which keeps the ledges inside the ring above them.
PEAKS = [
    (-84.0, 62.0, 17.0, [(-12.0, -3.0, 1.00, 0.90), (-3.0, 6.0, 0.76, 0.62), (6.0, 13.0, 0.50, 0.34), (13.0, 17.0, 0.26, 0.08)], 1),
    (-57.0, 56.0, 15.0, [(-12.0, -2.0, 1.00, 0.92), (-2.0, 7.0, 0.78, 0.64), (7.0, 15.0, 0.52, 0.36), (15.0, 21.0, 0.28, 0.10)], 2),
    (-34.0, 70.0, 12.0, [(-12.0, -4.0, 1.00, 0.88), (-4.0, 3.0, 0.74, 0.56), (3.0, 9.0, 0.44, 0.24)], 3),
    (-13.0, 84.0, 10.0, [(-12.0, -5.0, 1.00, 0.86), (-5.0, 1.0, 0.70, 0.48), (1.0, 5.0, 0.36, 0.16)], 4),
    (9.0, 88.0, 11.0, [(-12.0, -5.0, 1.00, 0.86), (-5.0, 2.0, 0.70, 0.48), (2.0, 6.0, 0.36, 0.16)], 5),
    (31.0, 72.0, 13.0, [(-12.0, -4.0, 1.00, 0.88), (-4.0, 3.0, 0.74, 0.56), (3.0, 10.0, 0.44, 0.24)], 6),
    (55.0, 58.0, 16.0, [(-12.0, -2.0, 1.00, 0.92), (-2.0, 8.0, 0.78, 0.64), (8.0, 16.0, 0.52, 0.36), (16.0, 22.0, 0.28, 0.10)], 7),
    (82.0, 64.0, 17.0, [(-12.0, -3.0, 1.00, 0.90), (-3.0, 6.0, 0.76, 0.62), (6.0, 12.0, 0.50, 0.34), (12.0, 16.0, 0.26, 0.08)], 8),
]

# (index into PEAKS, width in metres of the waterfall sheet that leaves its first ledge), from build_waterfall.
# The trees on a peak's ledges keep clear of its sheet.
FALLS = ((1, 3.2), (4, 4.0), (6, 3.0))

# Beside the island, where the camera sees past the wings. Tops stay under the temple's eaves so that they frame the
# field and do not stand over it (2026-11-25: tall rocks next to the stage drew the eye off the field).
SIDE_ROCKS = [
    (-62.0, 30.0, 21.0, [(-14.0, -6.0, 1.00, 0.90), (-6.0, 1.0, 0.78, 0.62), (1.0, 7.0, 0.50, 0.34), (7.0, 11.0, 0.26, 0.08)], 11),
    (-86.0, 52.0, 16.0, [(-14.0, -7.0, 1.00, 0.90), (-7.0, -1.0, 0.76, 0.58), (-1.0, 4.0, 0.46, 0.24)], 13),
    (66.0, 28.0, 22.0, [(-14.0, -6.0, 1.00, 0.90), (-6.0, 2.0, 0.78, 0.62), (2.0, 8.0, 0.50, 0.34), (8.0, 12.0, 0.26, 0.08)], 12),
    (90.0, 50.0, 16.0, [(-14.0, -7.0, 1.00, 0.90), (-7.0, 0.0, 0.76, 0.58), (0.0, 5.0, 0.46, 0.24)], 14),
]


# Rock spires beside the wings, close to the camera, with pines on top (2026-11-26). Why: REF01 has dark trees at
# the sides of its frame, and ours had white cloud there. From the game camera (0, 28, -40, 32 degrees down) the
# side rocks and the peaks are all in the top corners, behind the interface's panels; the two stretches of the
# frame that are neither interface nor field are the flanks, from a third of the way up to two thirds. A point of
# the left one is about (-36, 0, 14): x = -0.8 and y = +0.1 of the frame. A spire whose top stands just under y = 0
# there, with a pine 11 m tall on it, fills that flank and touches nothing of the platform (the wing ends at about
# x = -24). Its foot is in the cloud sea. side: -1 left, +1 right.
SPIRES = [
    (-37.0, -3.0, 6.0, [(-16.0, -8.0, 1.00, 0.95), (-8.0, -4.0, 0.74, 0.60), (-4.0, -1.0, 0.44, 0.20)], 21, -1),
    (38.5, -1.0, 5.4, [(-16.0, -7.0, 1.00, 0.94), (-7.0, -3.5, 0.72, 0.58), (-3.5, -0.5, 0.42, 0.18)], 22, 1),
]
PINES = []            # filled by build_rocks(): what build_pines() needs about each spire
PEAK_PINES = []       # filled by build_rocks(): (seed, cx, width of the waterfall sheet or 0, tops, foots) of each far peak

# BS_FAR_NOFARPINES=1 builds the far peaks without their trees, as until Q163: the rollback of the trees on the skyline.
NO_FAR_PINES = os.environ.get("BS_FAR_NOFARPINES") == "1"


def build_rocks():
    m = T.MB("FarRock")  # BS_FarRock: flat blue-grey, no texture; the fog does the rest
    # BS_FAR_OLDPEAKS=1 builds the skyline as it was until Q155 (stacked frustums: stratified()), for a side-by-side.
    old_peaks = os.environ.get("BS_FAR_OLDPEAKS") == "1"
    for i, (cx, cz, r, tiers, seed) in enumerate(PEAKS):
        # Broaden the distant skyline slightly so the battlefield reads as a floating realm, not an isolated arena.
        # The profile and heights stay intact, leaving the playable island and sightlines unchanged.
        skyline_r = r * 1.10
        if old_peaks:
            stratified(m, cx, Z0 + cz, skyline_r, tiers, seed)
        else:
            tops, foots = peak(m, cx, Z0 + cz, skyline_r, tiers, seed)     # the skyline: ragged peaks since Q156 (stratified() until Q155)
            if not NO_FAR_PINES:
                PEAK_PINES.append((seed, cx, dict(FALLS).get(i, 0.0), tops, foots))
    for cx, cz, r, tiers, seed in SIDE_ROCKS:
        stratified(m, cx, Z0 + cz, r, tiers, seed)
    for cx, cz, r, tiers, seed, side in SPIRES:
        tops, foots = stratified(m, cx, Z0 + cz, r, tiers, seed)
        PINES.append((seed, side, tops, foots))
    return m.finish()


def far_pine(m, foot, h, seed):
    """A pine for a distance (2026-11-29): a short trunk and three cones stacked with a little lean, the lowest the
    widest; about sixty triangles (the near pines of pine_lib take about 2,300). Same roles as the near pines
    (BS_Wood, BS_Pine, BS_PineLight), so it needs no material of its own.
    """
    lean = (0.12 * h * (T._h(1, seed, 91, 3) - 0.5), 0.12 * h * (T._h(2, seed, 92, 3) - 0.5))
    top = "BS_PineLight" if T._h(3, seed, 93, 3) < 0.25 else "BS_Pine"
    T.tube(m, foot, (foot[0] + lean[0], foot[1] + 0.42 * h, foot[2] + lean[1]), 0.045 * h, 0.030 * h, 4, "BS_Wood", cap=False)
    for i, (y0, y1, rad) in enumerate(((0.20, 0.62, 0.30), (0.46, 0.84, 0.22), (0.68, 1.0, 0.14))):
        a = (foot[0] + lean[0] * y0, foot[1] + y0 * h, foot[2] + lean[1] * y0)
        b = (foot[0] + lean[0] * y1, foot[1] + y1 * h, foot[2] + lean[1] * y1)
        T.tube(m, a, b, rad * h * (0.9 + 0.2 * T._h(4 + i, seed, 94, 3)), 0.02 * h, 7, top if i == 2 else "BS_Pine", cap=(i == 0))


def build_pines():
    """A tall pine on the top of each spire and two small ones on the ledge under it, towards the camera; and since
    2026-11-29 small pines along the ledges of the far peaks, on the side that faces the camera."""
    m = T.MB("FarPines")
    for seed, side, tops, foots in PINES:
        cap = tops[-1]
        c = tuple(sum(p[a] for p in cap) / len(cap) for a in range(3))
        pine_lib.pine(m, c, 10.5 + 1.5 * T._h(1, seed, 7, 3), seed, lean=(side * 1.8, -1.4), crown=0.95, n=8)
        ledge, inner = tops[-2], foots[-1]
        cc = tuple(sum(p[a] for p in ledge) / len(ledge) for a in range(3))
        n = len(ledge)
        for k, want in enumerate((-125.0, -55.0)):             # degrees in the x-z plane: -90 faces the camera
            i = min(range(n), key=lambda j: abs(math.degrees(math.atan2(ledge[j][2] - cc[2], ledge[j][0] - cc[0])) - want))
            a, b = ledge[i], inner[i]
            p = tuple(a[q] + 0.45 * (b[q] - a[q]) for q in range(3))
            pine_lib.pine(m, p, 5.0 + 1.6 * T._h(2, seed, 8 + k, 3), seed + 11 + k, lean=(side * 1.0, -0.8), crown=1.0, n=8, tiers=4)
    # The far peaks (Q164). REF01's distant islands carry dark pines along their edges; the skyline here was bare
    # rock. On the top rim of the first two tiers, between the rim and the wall of the tier above, on the side that
    # faces the camera; not every column, so that they stand in clumps with gaps; clear of the waterfall sheets.
    for seed, cx, fall, tops, foots in PEAK_PINES:
        for tier in (0, 1):
            outer, inner = tops[tier], foots[tier + 1]
            for k in range(len(outer)):
                a = 2.0 * math.pi * k / len(outer)
                if math.sin(a) > -0.30: continue                       # the camera looks towards +z: the near side is -z
                # Clumps and gaps along the rim (the first try kept every other column and read as a planted row).
                clump = 0.5 + 0.5 * math.sin(2.0 * a + 6.2832 * T._h(tier, seed, 87, 3))
                if T._h(k, seed, 81 + tier, 3) > 0.25 + 0.45 * clump: continue
                q = 0.30 + 0.30 * T._h(k, seed, 83 + tier, 3)
                p = tuple(outer[k][c] + q * (inner[k][c] - outer[k][c]) for c in range(3))
                if fall and math.sin(a) < -0.55 and abs(p[0] - cx) < 0.5 * fall + 2.0: continue
                far_pine(m, p, 3.2 + 1.6 * T._h(k, seed, 85 + tier, 3), seed * 1000 + tier * 60 + k)
    return m.finish()


def ribbon(x, z, w, y_top, y_bot, lean=0.0):
    """Vertical waterfall sheet: grid[i][j] with i down the fall, j across the width. Returns (grid, uv)."""
    steps = 16
    grid, uv = [], []
    for i in range(steps + 1):
        t = i / steps
        y = y_top + (y_bot - y_top) * t
        grid.append([(x + lean * t + (w if j else 0.0), y, z) for j in range(2)])
        uv.append([(j, t * 3.0) for j in range(2)])
    return grid, uv


def build_waterfall():
    m = T.MB("Waterfall")
    # Three ribbons, each in front of the first ledge of one peak on the stage-facing arc. A mass reaches out to
    # 1.2 r at most (radius jitter 1.16 times a lobe of 1.2), so each sheet sits just beyond that. Its normal
    # points back to the stage.
    for idx, w in FALLS:
        cx, cz, r, tiers, _ = PEAKS[idx]
        z_front = Z0 + cz - 1.0 * r - 1.0
        x = cx - 0.5 * w
        grid, uv = ribbon(x, z_front, w, tiers[0][1] - 0.5, -11.0, lean=0.6)
        m.sheet(grid, "BS_Water", (0, 0, -1), uv=uv, smooth=True)
    return m.finish()


def cloud_head(m, cx, y_base, cz, rx, ry, rz, seed, n=36):
    """One rounded cloud head: a bumpy dome on a short skirt, closed underneath.

    Five rings from the rim in, each sitting lower than the one outside it, and a slow noise around and across the
    dome moves every ring's height, so the top breaks into lobes. The fine lobes are not modelled: the cloud shader
    bends the normal with its own noise (Resources/Shaders/BS_Cloud.shader), which is why 36 columns are enough.
    """
    rings = (1.0, 0.80, 0.58, 0.36, 0.16)
    skirt = 0.35 * ry + 1.5

    def wobble(a, s, k):
        return T.fbm(math.cos(a) * 2.2 * s + seed, 0.7 * s + k * 0.013, math.sin(a) * 2.2 * s, seed=seed + 5, octaves=2) - 0.5

    pts = []
    for s in rings:
        for k in range(n):
            a = 2.0 * math.pi * k / n
            r = s * (1.0 + 0.16 * wobble(a, s, k + 40))                 # a ragged outline, the same for every ring
            dome = (1.0 - s * s) ** 0.62
            pts.append((cx + math.cos(a) * rx * r, y_base + ry * (dome * (0.80 + 0.44 * wobble(a, s, k)) + 0.10),
                        cz + math.sin(a) * rz * r))
    top = len(pts)
    pts.append((cx, y_base + ry * (0.80 + 0.44 * wobble(0.0, 0.0, 0) + 0.20), cz))
    b0 = len(pts)
    for k in range(n):
        a = 2.0 * math.pi * k / n
        r = 0.86 * (1.0 + 0.16 * wobble(a, 1.0, k + 40))
        pts.append((cx + math.cos(a) * rx * r, y_base - skirt, cz + math.sin(a) * rz * r))
    bot = len(pts)
    pts.append((cx, y_base - skirt, cz))
    faces, roles = [], []
    nr = len(rings)
    for i in range(nr - 1):
        for k in range(n):
            k1 = (k + 1) % n
            faces.append((i * n + k, i * n + k1, (i + 1) * n + k1, (i + 1) * n + k))
            roles.append("BS_Cloud")
    last = (nr - 1) * n
    for k in range(n):
        k1 = (k + 1) % n
        faces.append((last + k, last + k1, top)); roles.append("BS_Cloud")
        faces.append((b0 + k, b0 + k1, k1, k)); roles.append("BS_Cloud")
        faces.append((bot, b0 + k1, b0 + k)); roles.append("BS_Cloud")
    m.solid(pts, faces, roles)


# How far a bank rises above its old top (metres): the banks used to be flat mounds a few metres thick.
RISE = 3.5

# BS_FAR_OLDBANKS=1 builds the banks as they were from 2026-11-26 to 11-29 (one large head and three to five small
# ones, all on the same base): the rollback of the heaped billows.
OLD_BANKS = os.environ.get("BS_FAR_OLDBANKS") == "1"


def cloud_bank(m, cx, cz, rx, rz, y_top, thick, seed, n=36):
    """A cloud as a heap of billows (2026-11-29): a large head, lower and a little narrower than it was, with nine to
    thirteen smaller ones on and around it. The nearer a small one sits to the middle, the higher it stands, so that
    the small ones crown the large one instead of standing only at its foot.

    REF01's cloud sea is many rounded billows of much the same size crowded together, lit on top and blue-grey under.
    The banks of 2026-11-26 (one large head and three to five small ones, all on the same base) had one big dome for
    a silhouette, and read as lumps of rock (Docs/VERIFICATION_LOG.md 9.52, 9.55). y_top and thick are what they
    were: the foot stays at y_top - thick, and no head stands higher than the large head of the old banks did (a
    small one's lift plus its own height is less than the old height), so a near cloud never stands over a platform.
    """
    y_base = y_top - thick
    height = thick + RISE
    if OLD_BANKS:
        heads = [(0.0, 0.0, 0.0, 1.0, 1.0, n)]
        count = 3 + int(T._h(seed, 3, 1, 9) * 2.99)
        for i in range(count):
            a = 2.0 * math.pi * (i + 0.5 * T._h(seed, i, 2, 5)) / count
            d = 0.52 + 0.18 * T._h(seed, i, 3, 5)
            s = 0.50 + 0.22 * T._h(seed, i, 4, 5)
            heads.append((math.cos(a) * rx * d, math.sin(a) * rz * d, 0.0, s, s * (0.8 + 0.4 * T._h(seed, i, 5, 5)), 24))
    else:
        # (x, z, lift as a share of the bank's height, radius as a share of the bank's, height as a share, columns)
        heads = [(0.0, 0.0, 0.0, 0.80, 0.72, n)]
        count = 9 + int(T._h(seed, 3, 1, 9) * 3.99)
        for i in range(count):
            a = 2.0 * math.pi * (i + 0.7 * T._h(seed, i, 2, 5)) / count
            d = 0.20 + 0.68 * T._h(seed, i, 3, 5)
            s = 0.26 + 0.26 * T._h(seed, i, 4, 5)
            sh = s * (0.9 + 0.5 * T._h(seed, i, 5, 5))
            lift = (1.0 - d) * (1.0 - sh) * (0.30 + 0.50 * T._h(seed, i, 6, 5))
            heads.append((math.cos(a) * rx * d, math.sin(a) * rz * d, lift, s, sh, 16))
    for i, (hx, hz, lift, sr, sh, cols) in enumerate(heads):
        cloud_head(m, cx + hx, y_base + height * lift, cz + hz, rx * sr, height * sh, rz * sr, seed + 7 * i + 1, n=cols)


def build_cloud():
    """The cloud sea as banks: a ring around the island, two rows behind the plaza, and a row along each side."""
    m = T.MB("CloudSea", smooth=True)   # rounded mounds; flat shaded they read as ice floes
    seed = 30
    # A ring 54..80 m out from the island's middle. The island itself reaches about 43 m from that point, so the
    # banks sit outside it. Their tops are 1..4 m under the plaza (2026-11-26: raised from 4..6 m), high enough to
    # lap at the rim and to hide the floor between the island and the rocks beside it.
    ring_n = 16
    for i in range(ring_n):
        seed += 1
        a = 2 * math.pi * (i + 0.5) / ring_n
        dist = 54.0 + 26.0 * T._h(i, seed, 4, 7)
        x = math.cos(a) * dist
        z = -2.0 + math.sin(a) * dist * 0.9
        cloud_bank(m, x, z, 24.0 + 12.0 * T._h(i, seed, 5, 7), 18.0 + 8.0 * T._h(i, seed, 6, 7),
                   -2.5 + 1.5 * (T._h(i, seed, 7, 7) - 0.5), 7.0, seed)
    # (x_from, x_to, count, z_centre offset from Z0, bank half-width, bank half-depth, top height)
    rows = [
        (-170.0, 170.0, 7, 46.0, 62.0, 30.0, -4.0),
        (-190.0, 190.0, 8, 104.0, 80.0, 42.0, -6.0),
    ]
    for x0, x1, cnt, zc, rx0, rz0, yt in rows:
        for i in range(cnt):
            seed += 1
            hx = T._h(i, seed, 1, 7)
            hz = T._h(i, seed, 2, 7)
            hs = T._h(i, seed, 3, 7)
            x = x0 + (x1 - x0) * i / (cnt - 1) + 16.0 * (hx - 0.5)
            z = Z0 + zc + 12.0 * (hz - 0.5)
            rx = rx0 * (0.8 + 0.45 * hs)
            rz = rz0 * (0.8 + 0.45 * hz)
            cloud_bank(m, x, z, rx, rz, yt + 3.0 * (hs - 0.5), 9.0, seed)
    # Along each side, between the island's rim and the rocks beside it: what the camera sees past the wings.
    # Smaller and more numerous than the ring's banks, so that they read as separate cloud heads and not as a
    # snow field. (x, z offset from Z0, half-width, half-depth, top height)
    sides = [
        (-33.0, 2.0, 8.0, 7.0, -1.8), (-38.0, 14.0, 10.0, 8.0, -1.4), (-45.0, 27.0, 11.0, 9.0, -1.8),
        (-56.0, 40.0, 11.0, 9.0, -2.2), (-30.0, 30.0, 9.0, 8.0, -2.2),
        (35.0, 2.0, 8.0, 7.0, -1.8), (40.0, 14.0, 10.0, 8.0, -1.4), (47.0, 27.0, 11.0, 9.0, -1.8),
        (60.0, 38.0, 11.0, 9.0, -2.2), (32.0, 30.0, 9.0, 8.0, -2.2),
    ]
    for i, (x, z, rx, rz, yt) in enumerate(sides):
        seed += 1
        cloud_bank(m, x, Z0 + z, rx, rz, yt + 0.6 * (T._h(i, seed, 3, 7) - 0.5), 6.0, seed)
    return m.finish()


def mist_patch(m, cx, y, cz, rx, rz, seed, rise=0.6, n=24, rings=(1.0, 0.62, 0.28, 0.1)):
    """One veil of mist (BS_Mist): a shallow dome, its centre `rise` metres above a wavy rim, as a polar grid whose
    last column repeats the first so that it closes. A thin sheet: the holes are the shader's (_NoiseAlpha)."""
    grid = []
    for s in rings:
        row = []
        for j in range(n + 1):
            a = 2.0 * math.pi * j / n
            w = T.fbm(math.cos(a) * 1.9 + seed, 0.4, math.sin(a) * 1.9, seed=seed + 3, octaves=2) - 0.5
            r = s * (1.0 + 0.44 * w)
            row.append((cx + math.cos(a) * rx * r, y + rise * (1.0 - s * s), cz + math.sin(a) * rz * r))
        grid.append(row)
    m.sheet(grid, "BS_Mist", (0, 1, 0), smooth=True)


def build_mist():
    """Veils of mist lying against the foot of the platforms (2026-11-26).

    REF01 has cloud against the underside of the platform all round; here the stone rim met the cloud banks with
    nothing between. Thin sheets, drawn blended after everything opaque (Resources/Shaders/BS_Mist.shader): a ring
    just under the plaza's rim, a row along each wing's outer edge, and two beside the temple stage.
    """
    m = T.MB("Mist", smooth=True)
    seed = 60
    cx, cz = J["core"]["pos_xyz"][0], J["core"]["pos_xyz"][2]
    # The plaza's rim is 15.5 m from the core. The veils lie 2-4.5 m under its top and reach from just inside the
    # rim to about 10 m beyond it, over the rock shoulder.
    for i in range(11):
        seed += 1
        a = 2.0 * math.pi * (i + 0.35 * T._h(i, seed, 1, 5)) / 11
        d = 16.0 + 4.0 * T._h(i, seed, 2, 5)
        mist_patch(m, cx + math.cos(a) * d, -2.2 - 2.2 * T._h(i, seed, 3, 5), cz + math.sin(a) * d,
                   7.0 + 5.0 * T._h(i, seed, 4, 5), 5.0 + 3.5 * T._h(i, seed, 5, 5), seed, rise=0.4 + 0.5 * T._h(i, seed, 6, 5))
    # Along the outer edge of each wing (top at 6 m) and beside the temple stage (top at 8 m): world (x, z) of the
    # veil's centre and its height, taken from the layout (the wings lie between z = -3 and 14, the stage from 13).
    flanks = []
    for sx in (-1.0, 1.0):
        for x, z, y in ((22.5, 0.0, 3.4), (24.5, 7.5, 3.8), (22.0, 13.5, 4.2), (15.5, 19.5, 5.6), (14.5, 24.5, 5.4)):
            flanks.append((sx * x, z, y))
    for k, (x, z, y) in enumerate(flanks):
        seed += 1
        mist_patch(m, x + 1.5 * (T._h(k, seed, 1, 6) - 0.5), y + 0.8 * (T._h(k, seed, 2, 6) - 0.5), z + 1.5 * (T._h(k, seed, 3, 6) - 0.5),
                   5.5 + 3.0 * T._h(k, seed, 4, 6), 4.5 + 2.5 * T._h(k, seed, 5, 6), seed, rise=0.3 + 0.5 * T._h(k, seed, 6, 6))
    return m.finish()


def build_near_cloud():
    """Cloud heads lying against the foot of the platforms (2026-11-26).

    REF01 has cloud against the underside of the platform all round; the banks here stood 54 m and more out, so the
    stone rim met bare air and then the far cloud sea. These are the same clusters as the banks (cloud_bank), small
    and close: a ring round the plaza 19-24 m from the core, three along each wing's outer edge, two beside the
    temple stage. Every top stays under the walking surface beside it (0.47, 6 and 8 m), so a head can never stand
    over the field; from the camera, 28 m up, they only cover what is below the platforms.
    (Flat veils were tried first for this, build_mist: from the game camera they read as faint grey smudges on the
    cloud sea and are no longer built.)
    """
    m = T.MB("NearCloud", smooth=True)
    seed = 90
    cx, cz = J["core"]["pos_xyz"][0], J["core"]["pos_xyz"][2]
    for i in range(9):
        seed += 1
        a = 2.0 * math.pi * (i + 0.4 * T._h(i, seed, 1, 7)) / 9
        d = 19.0 + 5.0 * T._h(i, seed, 2, 7)
        top = -0.3 - 1.2 * T._h(i, seed, 3, 7)                    # the plaza's top is 0.47
        cloud_bank(m, cx + math.cos(a) * d, cz + math.sin(a) * d, 5.5 + 3.0 * T._h(i, seed, 4, 7), 4.5 + 2.5 * T._h(i, seed, 5, 7),
                   top - RISE, 5.0, seed, n=24)
    for sx in (-1.0, 1.0):
        for k, (x, z, top) in enumerate(((23.5, -1.0, 5.2), (25.5, 6.0, 5.5), (23.0, 12.5, 5.4), (15.5, 18.5, 7.3), (15.0, 24.5, 7.2))):
            seed += 1
            cloud_bank(m, sx * (x + 1.5 * (T._h(k, seed, 1, 7) - 0.5)), z + 1.5 * (T._h(k, seed, 2, 7) - 0.5),
                       4.5 + 2.5 * T._h(k, seed, 3, 7), 4.0 + 2.0 * T._h(k, seed, 4, 7), top - 0.5 * T._h(k, seed, 5, 7) - RISE, 4.5, seed, n=24)
    return m.finish()


def build_floor():
    """One flat sheet under everything. A single quad, its normal up (sheet() orients it)."""
    m = T.MB("CloudFloor")
    r, y = 620.0, -8.0
    m.sheet([[(-r, y, -r - 2.0), (r, y, -r - 2.0)], [(-r, y, r - 2.0), (r, y, r - 2.0)]], "BS_CloudSea", (0, 1, 0),
            smooth=False)
    return m.finish()


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bs_export.setup_scene_units()
    # Until 2026-11-26 there was a fifth object, Islets: two flat 34 m discs beside the island. From the game camera
    # they were the blank pale areas at both sides of the frame, so SIDE_ROCKS and the side cloud banks replace them.
    objs = [build_rocks(), build_waterfall(), build_cloud(), build_near_cloud(), build_floor(), build_pines()]
    for ob in objs:
        if ob.type == "MESH":
            print("[ENV_Far] %-10s tris=%d" % (ob.name, T.tris(ob)))
    if os.environ.get("BS_FAR_NOEXPORT") == "1":
        print("[ENV_Far] preview only (BS_FAR_NOEXPORT=1): the .blend and the FBX are not written")
    else:
        os.makedirs(os.path.dirname(FBX), exist_ok=True)
        os.makedirs(os.path.dirname(BLEND), exist_ok=True)
        bpy.ops.wm.save_as_mainfile(filepath=BLEND)
        bs_export.export_fbx(FBX, objects=objs)
        print("[ENV_Far] exported", FBX)

    # QC only: the temple stage proxy and the game camera, so the backdrop is judged in context
    stage = T.MB("QC_Stage")
    T.box_b(stage, 0.0, 0.0, Z0 + 4.0, 26.0, 8.0, 14.0, "BS_StoneBase", top="BS_Stone")
    stage.finish()
    T.qc_world(sky=0.9, sun=3.4)
    game = T.qc_cam("QC_GameCam", T.GAME_CAM, T.GAME_AIM, fov_v=44.0)
    T.qc_render(os.path.join(EVID, "far_gamecam.jpg"), game, res=(1280, 720))
    wide = T.qc_cam("QC_WideCam", (0.0, 40.0, Z0 - 60.0), (0.0, 0.0, Z0 + 30.0), fov_v=50.0)
    T.qc_render(os.path.join(EVID, "far_wide.jpg"), wide, res=(1280, 720))
    # close look at the waterfalls from the stage edge, to separate geometry errors from fog and alpha
    falls = T.qc_cam("QC_FallsCam", (0.0, 14.0, Z0 + 8.0), (0.0, 4.0, Z0 + 40.0), fov_v=50.0)
    T.qc_render(os.path.join(EVID, "far_falls.jpg"), falls, res=(1280, 720))
    # the left spire and its pines from above the plaza's edge: the trees' shape and where they stand
    spire = T.qc_cam("QC_SpireCam", (-12.0, 9.0, -8.0), (-37.0, 3.0, 13.0), fov_v=40.0)
    T.qc_render(os.path.join(EVID, "far_spire.jpg"), spire, res=(1280, 720))


if __name__ == "__main__":
    main()
