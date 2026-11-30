"""Side-by-side sheets of existing captures, for evidence folders under Evidence/art/.

    python Tools\\py\\capture_sheet.py <out folder under Evidence\\art> "<title>" <caption>=<Evidence sub path>[,<caption>=...]
    Optional first argument "-size WxH" (default 800x450 per tile, two tiles per row).

Every source capture must be a real Player capture that already exists (png or jpg) and has a
same-name .json next to it. The sheet is written with a same-name .json listing the sources.
The output folder must not already contain the sheet (evidence is write-once).
"""
import json
import os
import sys

from PIL import Image, ImageDraw


def main(argv):
    w, h = 800, 450
    args = list(argv)
    if args and args[0] == "-size":
        w, h = [int(v) for v in args[1].split("x")]
        args = args[2:]
    out, title, items = args[0], args[1], args[2:]
    base = os.path.join(os.getcwd(), "Evidence")
    out_dir = os.path.join(base, "art", out)
    os.makedirs(out_dir, exist_ok=True)
    tiles, sources = [], []
    for item in items:
        caption, rel = item.split("=", 1)
        src = None
        for ext in (".png", ".jpg"):
            p = os.path.join(base, rel + ext)
            if os.path.isfile(p):
                src = p
                break
        if src is None:
            raise SystemExit("missing capture: " + rel)
        if not os.path.isfile(os.path.splitext(src)[0] + ".json"):
            raise SystemExit("capture has no same-name .json: " + rel)
        tiles.append((Image.open(src).convert("RGB"), caption))
        sources.append(rel)
    rows = (len(tiles) + 1) // 2
    sheet = Image.new("RGB", (w * 2, h * rows + 26), (20, 20, 20))
    d = ImageDraw.Draw(sheet)
    d.text((6, 8), title, fill=(255, 255, 255))
    for i, (im, caption) in enumerate(tiles):
        x, y = (i % 2) * w, 26 + (i // 2) * h
        sheet.paste(im.resize((w, h), Image.LANCZOS), (x, y))
        d.rectangle([x, y, x + 7 * len(caption) + 10, y + 16], fill=(0, 0, 0))
        d.text((x + 5, y + 2), caption, fill=(255, 255, 255))
    # The sheet is named after its output folder and is never overwritten.
    name = os.path.basename(out.rstrip("\\/")) + ".jpg"
    path = os.path.join(out_dir, name)
    if os.path.exists(path):
        raise SystemExit("sheet already exists (write-once): " + path)
    sheet.save(path, quality=92)
    meta = {"sheet": name, "kind": "side-by-side of real Unity Player captures",
            "label": "[AUTO] captures launched by the development agent; not a human play session",
            "title": title, "sources": sources}
    with open(os.path.splitext(path)[0] + ".json", "w", encoding="utf-8") as f:
        json.dump(meta, f, ensure_ascii=False, indent=2)
    print(path)
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
