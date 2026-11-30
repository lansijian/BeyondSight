"""A stylised pine, for the scenery around the island (2026-11-26).

Why: REF01 has dark green pines on the cliffs and in the foreground; ours had none, and the palette had no green at
all but the blossom trees' leaves (Evidence/art/PaintOver01_Q60, LookDevPass02_Q65). The game frame had 4% dark
pixels where REF01 has 23%.

The shape is the pine of Chinese painting: a leaning trunk, branches that reach out sideways in tiers, and flat
needle pads like small clouds at their ends. Geometry only, no cards, so it stands at 60-110 m with the fog.
All points are Unity world metres (x right, y up, z away from the game camera); env_temple_lib maps them.
Roles: BS_Wood (trunk and branches), BS_Pine / BS_PineLight (top of a pad), BS_Leaf (under a pad).

    import pine_lib
    pine_lib.pine(mesh_builder, (x, y, z), height=9.0, seed=3)
"""
import math

import env_temple_lib as T

ROLES = ("BS_Wood", "BS_Pine", "BS_PineLight", "BS_Leaf")

# The form of the pads and branches (2026-11-30). BS_PINE_OLD=1 builds the pines as until Q192: nine rim points on a
# pad with one crown, three pads to a branch. Since then a pad has twelve rim points in a lobed outline with tufts on
# its top, and a branch carries five smaller pads instead of three (PineStudy03 against PineStudy04).
import os
OLD = os.environ.get("BS_PINE_OLD") == "1"


def pad(m, c, rx, rz, th, seed, top_role, yaw=0.0, droop=(0.0, 0.0), n=10):
    """One needle pad: a flat, bumpy lens.

    c is the centre of its rim. rx, rz are its radii; the rim rises 0.9*th to a slightly off-centre crown and the
    underside hangs 0.6*th. droop = (dx, dz): how far the rim falls per metre along that direction (the pad tips
    down away from the trunk). Each rim point has its own radius, and every pad has its own outline.
    """
    hx, hz = droop
    if not OLD:
        n = max(n, 12)
    ph = 6.2832 * T._h(3, seed, 5, 3)
    rim = []
    for i in range(n):
        a = 2.0 * math.pi * i / n + yaw
        k = 1.0 + 0.42 * (T._h(i, seed, 1, 5) - 0.5)
        if not OLD:
            # a lobed outline: three and five lobes round the pad, each pad with its own phase
            k += 0.15 * math.sin(3.0 * a + ph) + 0.09 * math.sin(5.0 * a + 2.0 * ph)
        ex, ez = math.cos(a) * rx * k, math.sin(a) * rz * k
        ey = -0.3 * th * T._h(i, seed, 2, 5) - (hx * ex + hz * ez)
        if not OLD:
            ey += 0.22 * th * T._h(i, seed, 7, 3)          # some of the rim sits higher: a torn edge
        rim.append((c[0] + ex, c[1] + ey, c[2] + ez))
    mid = []
    for i in range(n):
        ex, ez = (rim[i][0] - c[0]) * 0.5, (rim[i][2] - c[2]) * 0.5
        my = c[1] + 0.6 * th - 0.5 * (hx * ex + hz * ez)
        if not OLD:
            my += 0.45 * th * (T._h(i, seed, 8, 3) - 0.3)    # tufts: the top is not one crown but bumps
        mid.append((c[0] + ex, my, c[2] + ez))
    top = (c[0] + 0.12 * rx * (T._h(1, seed, 3, 5) - 0.5), c[1] + th, c[2] + 0.12 * rz * (T._h(2, seed, 3, 5) - 0.5))
    low = [(c[0] + (rim[i][0] - c[0]) * 0.45, c[1] - 0.42 * th, c[2] + (rim[i][2] - c[2]) * 0.45) for i in range(n)]
    bot = (c[0], c[1] - 0.6 * th, c[2])
    pts = rim + mid + low + [top, bot]
    ti, bi = 3 * n, 3 * n + 1
    faces, roles = [], []
    for i in range(n):
        j = (i + 1) % n
        faces.append((i, j, n + j, n + i))
        faces.append((n + i, n + j, ti))
        faces.append((j, i, 2 * n + i, 2 * n + j))
        faces.append((2 * n + j, 2 * n + i, bi))
        roles += [top_role, top_role, "BS_Leaf", "BS_Leaf"]
    m.solid(pts, faces, roles)


def pine(m, foot, h, seed, lean=(0.0, 0.0), crown=1.0, n=9, tiers=5, lowest=0.22, reach=0.40):
    """A pine `h` metres tall standing on `foot`.

    lean: how far (dx, dz) the top of the trunk stands from its foot. crown: width factor of the whole crown.
    lowest: where on the trunk the lowest tier of branches leaves (0 foot, 1 top). reach: how far a branch of the
    lowest tier reaches as a share of the height (the tiers above reach less). About 2,300 triangles at n = 9.

    The first version (Evidence/art/PineStudy01) had one small pad at the end of each of six branches and one large
    one on top: from the side it read as a stick with a lollipop. This one has tiers of two or three branches, each
    with three pads that overlap their neighbours, and a flat cluster on top.
    """
    r0 = 0.022 * h * (1.15 + 0.3 * T._h(1, seed, 11, 2))
    seg = 6
    path = []
    for i in range(seg + 1):
        t = i / seg
        s = T.smoothstep(t)
        w = 0.06 * h * math.sin(math.pi * t)
        path.append((foot[0] + lean[0] * s + (T._h(i, seed, 21, 4) - 0.5) * w,
                     foot[1] + h * 0.90 * t,
                     foot[2] + lean[1] * s + (T._h(i, seed, 22, 4) - 0.5) * w))
    radii = [r0 * (1.0 - 0.9 * (i / seg) ** 0.8) + 0.015 for i in range(seg + 1)]
    for i in range(seg):
        T.tube(m, path[i], path[i + 1], radii[i], radii[i + 1], 7, "BS_Wood", cap=True)

    def trunk_at(t):
        f = t * seg
        i = min(int(f), seg - 1)
        k = f - i
        return tuple(T.lerp(path[i][a], path[i + 1][a], k) for a in range(3)), T.lerp(radii[i], radii[i + 1], k)

    def up(p, dy):
        return (p[0], p[1] + dy, p[2])

    def off(p, dx, dz, dy):
        return (p[0] + dx, p[1] + dy, p[2] + dz)

    def top_role(sd, t):
        # The upper tiers and some of the others are the paler green.
        return "BS_PineLight" if T._h(sd, seed, 35, 3) < 0.25 + 0.45 * t else "BS_Pine"

    def branch(p, r, az, L, sd, t):
        """One branch: a pad at its end, one stacked above it two thirds along, and a side shoot with a third."""
        dx, dz = math.cos(az), math.sin(az)
        q1, q2, q3 = off(p, dx * L * 0.42, dz * L * 0.42, 0.10 * L), off(p, dx * L * 0.78, dz * L * 0.78, 0.07 * L), off(p, dx * L, dz * L, -0.02 * L)
        rb = max(0.025, r * 0.40)
        T.tube(m, p, q1, rb, rb * 0.8, 5, "BS_Wood")
        T.tube(m, q1, q2, rb * 0.8, rb * 0.55, 5, "BS_Wood")
        T.tube(m, q2, q3, rb * 0.55, 0.02, 5, "BS_Wood")
        pr = L * (0.56 + 0.10 * T._h(sd, seed, 33, 3))
        if not OLD:
            pr *= 0.84                                     # smaller pads, but five of them
        droop = (dx * 0.12, dz * 0.12)
        pad(m, up(q3, 0.04 * L), pr, pr * (0.76 + 0.20 * T._h(sd, seed, 34, 3)), 0.36 * pr, seed + 10 * sd, top_role(sd, t), yaw=az, droop=droop, n=n)
        pad(m, up(q2, 0.16 * L), pr * 0.60, pr * 0.48, 0.36 * pr * 0.60, seed + 10 * sd + 1, top_role(sd + 1, t), yaw=az + 0.4, droop=droop, n=n)
        side = az + (1.0 if sd % 2 == 0 else -1.0) * math.radians(75.0)
        s0 = off(p, dx * L * 0.50, dz * L * 0.50, 0.06 * L)
        s1 = off(s0, math.cos(side) * L * 0.38, math.sin(side) * L * 0.38, 0.03 * L)
        T.tube(m, s0, s1, rb * 0.6, 0.02, 5, "BS_Wood")
        pad(m, s1, pr * 0.66, pr * 0.52, 0.36 * pr * 0.66, seed + 10 * sd + 2, top_role(sd + 2, t), yaw=side,
            droop=(math.cos(side) * 0.12, math.sin(side) * 0.12), n=n)
        if not OLD:
            # A fourth pad set higher over the end of the branch, and a second side shoot the other way: the branch
            # reads as a cluster of needle clouds, not three plates.
            pad(m, up(q3, 0.20 * L), pr * 0.55, pr * 0.42, 0.30 * pr * 0.55, seed + 10 * sd + 3, top_role(sd + 3, t), yaw=az + 0.9, droop=droop, n=n)
            side2 = az - (1.0 if sd % 2 == 0 else -1.0) * math.radians(95.0)
            s0b = off(p, dx * L * 0.30, dz * L * 0.30, 0.05 * L)
            s2 = off(s0b, math.cos(side2) * L * 0.30, math.sin(side2) * L * 0.30, 0.02 * L)
            T.tube(m, s0b, s2, rb * 0.5, 0.02, 5, "BS_Wood")
            pad(m, s2, pr * 0.50, pr * 0.40, 0.30 * pr * 0.50, seed + 10 * sd + 4, top_role(sd + 4, t), yaw=side2,
                droop=(math.cos(side2) * 0.12, math.sin(side2) * 0.12), n=n)

    # Tiers from the foot up: three branches on the lower two, two above, one just under the top.
    counts = (3, 3, 2, 2, 1, 1)[:max(1, tiers)]
    lowest = max(lowest, 0.22 + 0.55 / h)      # a 4 m tree's lowest tier is 0.8 m above its foot, not 0.3
    sd = 0
    for k, count in enumerate(counts):
        t = lowest + (0.84 - lowest) * (k / max(1, len(counts) - 1)) + 0.02 * (T._h(k, seed, 41, 3) - 0.5)
        p, r = trunk_at(t)
        for j in range(count):
            az = math.radians(k * 65.0 + j * (360.0 / count) + 40.0 + 70.0 * (T._h(k * 4 + j, seed, 42, 3) - 0.5))
            L = h * crown * (reach * (1.0 - t) ** 1.3 + 0.07) * (0.78 + 0.44 * T._h(k * 4 + j, seed, 43, 3))
            branch(p, r, az, L, sd, t)
            sd += 1

    # The top: a flat cluster of three pads around the end of the trunk and a small tuft on the leader. The pads
    # here are as flat as the others (a third of their radius): as thick lenses they stood up like three peaks
    # (Evidence/art/PineStudy02).
    top = path[-1]
    w = h * crown
    pad(m, up(top, 0.035 * h), 0.125 * w, 0.115 * w, 0.045 * h, seed + 99, "BS_PineLight", n=n)
    pad(m, off(top, 0.115 * w, 0.04 * w, -0.005 * h), 0.105 * w, 0.09 * w, 0.042 * h, seed + 98, "BS_Pine", yaw=0.5, droop=(0.08, 0.03), n=n)
    pad(m, off(top, -0.095 * w, -0.075 * w, 0.005 * h), 0.10 * w, 0.085 * w, 0.042 * h, seed + 97, "BS_PineLight", yaw=1.1, droop=(-0.08, -0.06), n=n)
    pad(m, up(top, 0.115 * h), 0.05 * w, 0.045 * w, 0.03 * h, seed + 96, "BS_PineLight", n=n)
