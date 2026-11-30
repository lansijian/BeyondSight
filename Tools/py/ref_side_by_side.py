"""Put a REF concept image (left) next to a real Player capture (right).

    D:\\miniconda\\python.exe Tools\\py\\ref_side_by_side.py <REF.jpg> <player.png> <out.jpg> "<caption for the right panel>"

Both panels are resized to 1280x720 so composition can be compared directly. Evidence rule: REF on the left,
the capture on the right, and the REF number in the file name. The capture keeps its own <name>.json
metadata next to the PNG; this file is only a viewing aid and is never an acceptance reference.
"""
import sys

from PIL import Image, ImageDraw

W, H = 1280, 720
ref, player, out = sys.argv[1:4]
caption = sys.argv[4] if len(sys.argv) > 4 else player

a = Image.open(ref).convert("RGB").resize((W, H), Image.LANCZOS)
b = Image.open(player).convert("RGB").resize((W, H), Image.LANCZOS)
sheet = Image.new("RGB", (W * 2 + 10, H + 24), (24, 24, 24))
sheet.paste(a, (0, 24))
sheet.paste(b, (W + 10, 24))
d = ImageDraw.Draw(sheet)
d.text((8, 6), "REF (concept art, direction only - not an acceptance target): " + ref.replace("\\", "/").split("/")[-1], fill=(255, 255, 255))
d.text((W + 18, 6), "PLAYER capture: " + caption, fill=(255, 255, 255))
sheet.save(out, quality=88)
print("wrote", out, sheet.size)
