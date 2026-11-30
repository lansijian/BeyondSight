"""The application icon of 界隙 BeyondSight for the store listing (AR03, 2026-12-01).

    python Tools/py/make_icon.py --out <folder>

Writes 界隙_图标_1024.png and 界隙_图标_512.png: an ink-teal disc in a bronze ring, a jade rift in the middle,
the three lanes as thin bronze lines going out from it. Drawn here, so that nothing is taken from elsewhere.
"""
import argparse, math, os
from PIL import Image, ImageDraw, ImageFilter

INK = (10, 42, 46)
INK_DARK = (5, 24, 27)
BRONZE = (204, 143, 71)
BRONZE_LIGHT = (232, 184, 116)
JADE = (107, 219, 184)
JADE_LIGHT = (190, 245, 226)


def icon(size):
    s = size / 1024.0
    image = Image.new('RGBA', (size, size), (0, 0, 0, 0))
    glow = Image.new('RGBA', (size, size), (0, 0, 0, 0))
    d = ImageDraw.Draw(glow)

    # The disc, darker towards the edge.
    disc = Image.new('RGBA', (size, size), (0, 0, 0, 0))
    dd = ImageDraw.Draw(disc)
    steps = 48
    for i in range(steps, 0, -1):
        t = i / steps
        r = 500 * s * t
        colour = tuple(int(INK[k] * (1 - (1 - t) * 0.55) + INK_DARK[k] * ((1 - t) * 0.55)) for k in range(3)) + (255,)
        dd.ellipse((512 * s - r, 512 * s - r, 512 * s + r, 512 * s + r), fill=colour)
    image.alpha_composite(disc)

    # Three lanes: thin bronze lines from the rift to the lower rim (a fan), fading towards the rim.
    lanes = Image.new('RGBA', (size, size), (0, 0, 0, 0))
    ld = ImageDraw.Draw(lanes)
    for angle in (62, 90, 118):
        a = math.radians(angle)
        x0, y0 = 512 * s + math.cos(a) * 150 * s, 512 * s + math.sin(a) * 150 * s
        x1, y1 = 512 * s + math.cos(a) * 455 * s, 512 * s + math.sin(a) * 455 * s
        ld.line((x0, y0, x1, y1), fill=BRONZE + (120,), width=max(2, int(10 * s)))
    lanes = lanes.filter(ImageFilter.GaussianBlur(2 * s))
    image.alpha_composite(lanes)

    # The rift: a tall pointed oval of jade, its glow around it.
    def lens(cx, cy, half_w, half_h, n=120):
        pts = []
        for i in range(n):
            t = 2 * math.pi * i / n
            pts.append((cx + math.cos(t) * half_w * (1 - 0.55 * math.sin(t) ** 2), cy + math.sin(t) * half_h))
        return pts

    d.polygon(lens(512 * s, 500 * s, 150 * s, 300 * s), fill=JADE + (200,))
    glow = glow.filter(ImageFilter.GaussianBlur(34 * s))
    image.alpha_composite(glow)
    d2 = ImageDraw.Draw(image)
    d2.polygon(lens(512 * s, 500 * s, 92 * s, 250 * s), fill=JADE + (255,))
    d2.polygon(lens(512 * s, 500 * s, 38 * s, 190 * s), fill=JADE_LIGHT + (255,))
    # A core of light in the rift.
    core = Image.new('RGBA', (size, size), (0, 0, 0, 0))
    ImageDraw.Draw(core).ellipse((512 * s - 46 * s, 500 * s - 46 * s, 512 * s + 46 * s, 500 * s + 46 * s), fill=(255, 250, 235, 235))
    core = core.filter(ImageFilter.GaussianBlur(12 * s))
    image.alpha_composite(core)

    # The bronze ring, with a lighter inner line.
    ring = Image.new('RGBA', (size, size), (0, 0, 0, 0))
    rd = ImageDraw.Draw(ring)
    for cx, cy, w, colour in ((512, 512, 26, BRONZE), (512, 512, 6, BRONZE_LIGHT)):
        r = 468
        rd.ellipse(((cx - r) * s, (cy - r) * s, (cx + r) * s, (cy + r) * s), outline=colour + (255,), width=max(2, int(w * s)))
    image.alpha_composite(ring)
    # Six small bronze studs on the ring: the rift gates.
    for k in range(6):
        a = math.radians(30 + 60 * k)
        x, y = 512 * s + math.cos(a) * 468 * s, 512 * s + math.sin(a) * 468 * s
        r = 20 * s
        d2.ellipse((x - r, y - r, x + r, y + r), fill=BRONZE_LIGHT + (255,))
    return image


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--out', required=True)
    a = ap.parse_args()
    os.makedirs(a.out, exist_ok=True)
    master = icon(1024)
    master.save(os.path.join(a.out, '界隙_图标_1024.png'))
    master.resize((512, 512), Image.LANCZOS).save(os.path.join(a.out, '界隙_图标_512.png'))
    master.resize((256, 256), Image.LANCZOS).save(os.path.join(a.out, '界隙_图标_256.png'))
    print('written to', a.out)


if __name__ == '__main__':
    main()
