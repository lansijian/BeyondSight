"""Stack the per-frame stills written by Tools/blender/render_nex_takes.py into one contact sheet per character.

    python Tools/py/nex_takes_sheet.py <frame_dir>

f_<file>_<action>_<index>.png -> takes_<file>.jpg: one row per action (labelled), frames left to right.
The single-frame PNGs stay where they are; nothing is deleted.
"""
import glob
import os
import re
import sys

from PIL import Image, ImageDraw

PAT = re.compile(r"f_(?P<file>.+?)_(?P<action>[A-Za-z]+)_(?P<idx>\d+)\.png$")


def main():
    frame_dir = sys.argv[1]
    files = sorted(glob.glob(os.path.join(frame_dir, "f_*.png")))
    rows = {}
    for f in files:
        m = PAT.match(os.path.basename(f))
        if not m:
            continue
        rows.setdefault((m.group("file"), m.group("action")), []).append((int(m.group("idx")), f))
    if not rows:
        print("no frames in", frame_dir)
        return
    per_file = {}
    for (name, action), lst in rows.items():
        per_file.setdefault(name, []).append((action, [p for _, p in sorted(lst)]))
    for name, actions in per_file.items():
        w = h = None
        for _, paths in actions:
            for p in paths:
                im = Image.open(p)
                w, h = im.size
                break
            if w:
                break
        n = max(len(p) for _, p in actions)
        label = 26
        sheet = Image.new("RGB", (n * w, len(actions) * (h + label) + label), (24, 26, 30))
        draw = ImageDraw.Draw(sheet)
        for col in range(n):
            draw.text((col * w + 6, 6), "frame %d" % col, fill=(230, 230, 230))
        for r, (action, paths) in enumerate(actions):
            y = label + r * (h + label)
            draw.text((6, y + 6), action, fill=(255, 220, 150))
            for c, p in enumerate(paths):
                sheet.paste(Image.open(p).convert("RGB"), (c * w, y + label))
        out = os.path.join(frame_dir, "takes_%s.jpg" % name)
        sheet.save(out, quality=88)
        print(out, sheet.size, [a for a, _ in actions])


if __name__ == "__main__":
    main()
