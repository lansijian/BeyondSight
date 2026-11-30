"""Paint-over study over a real game-camera frame (2026-11-26).

A paint-over is the art team's way of agreeing on a target before modelling anything: the concept is painted over a
screenshot of the game, and the differences say what to change. This one is done with arithmetic on the pixels, so
it can only propose things that are a matter of tone and placement; it cannot show a model that does not exist yet.
It puts REF01 next to the frame and next to the painted frame, and writes the list of differences it painted.

What it paints (each one is a step that could be done in the game: most are grading values, two are geometry):
  1. a stronger warm-light / cool-shade split (the game already has a light one; ShadowsMidtonesHighlights)
  2. a warm glow from the sun's side of the frame, cooler in the far corner
  3. cloud lying against the foot of the platforms (geometry: the mist veils)
  4. haze that lifts and cools everything far away
  5. a slight vignette that keeps the eye on the field
The HUD is taken from the original frame untouched.

Usage: python Tools/py/paint_over.py <frame.png> <out_dir> "<caption>"
  <out_dir> is under Evidence/art/ and must be new (evidence folders are write-once).
"""
import glob
import os
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
REF_GLOB = os.path.join(os.path.dirname(ROOT), "BeyondSight_V17_Claude_Studio_Relaunch", "07_References", "REF", "REF01*.jpg")

# HUD rectangles in a 1600x900 frame (x0, y0, x1, y1): restored from the original after painting.
HUD = [(0, 0, 1600, 70), (10, 70, 370, 156), (1372, 70, 1590, 234), (10, 790, 762, 900), (790, 824, 1090, 864), (1118, 820, 1590, 868)]


def smooth(x, a, b):
    t = np.clip((x - a) / (b - a), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def paint(img):
    a = np.asarray(img.convert("RGB")).astype(np.float64) / 255.0
    h, w, _ = a.shape
    lum = a[..., 0] * 0.2126 + a[..., 1] * 0.7152 + a[..., 2] * 0.0722

    # 1. Warm light, cool shade, stronger than the game's own.
    shade = smooth(lum, 0.62, 0.18)[..., None]
    light = smooth(lum, 0.55, 0.95)[..., None]
    a = a * (1.0 - shade * 0.16) + a * np.array([0.86, 0.93, 1.14]) * shade * 0.16
    a = a * (1.0 - light * 0.22) + a * np.array([1.10, 1.045, 0.95]) * light * 0.22

    # 2. The sun stands in front and to the left, low: a warm glow from the upper left, cool in the lower right corner.
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float64)
    u, v = xx / w, yy / h
    glow = np.clip(1.0 - np.sqrt((u + 0.25) ** 2 + (v + 0.2) ** 2) / 1.15, 0.0, 1.0) ** 2
    far = np.clip(1.0 - np.sqrt((u - 1.2) ** 2 + (v - 1.2) ** 2) / 1.15, 0.0, 1.0) ** 2
    a = a + glow[..., None] * np.array([0.05, 0.03, 0.005]) - far[..., None] * np.array([0.0, 0.005, 0.02])
    a = np.clip(a, 0.0, 1.0)

    # 3. Cloud against the foot of the platforms: soft white bands along the plaza's rim and the wings' outer edges.
    veil = Image.new("L", (w, h), 0)
    d = ImageDraw.Draw(veil)
    cx, cy, rx, ry = 800.0, 690.0, 360.0, 190.0            # the plaza's rim as the camera sees it
    for k in range(28):
        t = 2.0 * np.pi * k / 28.0
        if np.sin(t) < -0.55:
            continue                                        # not behind the plaza: the camera does not see there
        px, py = cx + np.cos(t) * rx, cy + np.sin(t) * ry
        r = 46.0 + 26.0 * ((k * 37) % 11) / 10.0
        d.ellipse((px - r * 1.5, py - r * 0.55, px + r * 1.5, py + r * 0.55), fill=150)
    for sx in (-1.0, 1.0):
        for px, py in ((800 + sx * 430, 420), (800 + sx * 470, 330), (800 + sx * 380, 520), (800 + sx * 250, 265), (800 + sx * 330, 250)):
            d.ellipse((px - 80, py - 26, px + 80, py + 26), fill=130)
    veil = veil.filter(ImageFilter.GaussianBlur(26))
    vm = np.asarray(veil).astype(np.float64) / 255.0
    a = a * (1.0 - vm[..., None] * 0.5) + np.array([0.93, 0.95, 0.99]) * vm[..., None] * 0.5

    # 4. Distance: everything above the horizon lifts a little and loses colour.
    haze = (smooth(v.astype(np.float64), 0.30, 0.07) * 0.22)[..., None]
    mean = a.mean(axis=2, keepdims=True)
    grey = mean * np.array([0.94, 0.98, 1.06])
    a = a * (1.0 - haze) + grey * haze

    # 5. Vignette.
    r = np.sqrt(((u - 0.5) * 1.25) ** 2 + ((v - 0.5) * 1.6) ** 2)
    a = a * (1.0 - 0.16 * np.clip(r - 0.42, 0.0, 1.0))[..., None]
    return Image.fromarray((np.clip(a, 0.0, 1.0) * 255.0 + 0.5).astype(np.uint8), "RGB")


def main():
    frame, out, caption = sys.argv[1], sys.argv[2], sys.argv[3] if len(sys.argv) > 3 else ""
    out_dir = out if os.path.isabs(out) else os.path.join(ROOT, "Evidence", "art", out)
    os.makedirs(out_dir, exist_ok=True)
    if any(f.lower().endswith((".jpg", ".png")) for f in os.listdir(out_dir)):
        raise SystemExit("refuse: " + out_dir + " already holds an image; evidence folders are write-once")
    src = Image.open(frame).convert("RGB")
    if src.size != (1600, 900):
        raise SystemExit("the frame is expected at 1600x900 (the HUD rectangles are in that size); got %s" % (src.size,))
    painted = paint(src)
    for x0, y0, x1, y1 in HUD:
        painted.paste(src.crop((x0, y0, x1, y1)), (x0, y0))
    painted.save(os.path.join(out_dir, "painted.png"))
    ref = Image.open(sorted(glob.glob(REF_GLOB))[0]).convert("RGB").resize((1280, 720), Image.LANCZOS)
    s = 1280 / 1600
    sheet = Image.new("RGB", (1280, 720 * 3 + 96), (20, 22, 26))
    d = ImageDraw.Draw(sheet)
    for k, (label, im) in enumerate((("REF01, the direction", ref), ("the game, Q60, game camera (scripted player [AUTO])", src), ("painted over: a target to aim at, not a result", painted))):
        y = 8 + k * (720 + 32)
        d.text((8, y), label, fill=(235, 235, 235))
        sheet.paste(im.resize((1280, 720), Image.LANCZOS) if im.size != (1280, 720) else im, (0, y + 22))
    d.text((8, 720 * 3 + 80), caption[:190], fill=(200, 200, 200))
    sheet.save(os.path.join(out_dir, "paint_over.jpg"), quality=90)
    with open(os.path.join(out_dir, "qc.txt"), "w", encoding="utf-8") as f:
        f.write("Paint-over study. NOT game evidence: the lower picture is the middle one repainted with Tools/py/paint_over.py\n"
                "(tone and haze by arithmetic, cloud at the foot of the platforms painted as blurred bands; the HUD is the original's).\n"
                "frame: %s\n%s\n" % (frame, caption))
    print("wrote", os.path.join(out_dir, "paint_over.jpg"))


if __name__ == "__main__":
    main()
