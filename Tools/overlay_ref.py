"""Compose Player captures against a REF image: side-by-side and 50% blend.
usage: overlay_ref.py <player.png> <REF.jpg> <out_prefix>
Both are resized to 1280x720 so composition and scale can be compared directly.
"""
import sys
from PIL import Image, ImageDraw

player, ref, out = sys.argv[1:4]
W, H = 1280, 720
a = Image.open(player).convert("RGB").resize((W, H), Image.LANCZOS)
b = Image.open(ref).convert("RGB").resize((W, H), Image.LANCZOS)

side = Image.new("RGB", (W * 2, H + 22), (24, 24, 24))
side.paste(a, (0, 22)); side.paste(b, (W, 22))
d = ImageDraw.Draw(side)
d.text((8, 5), "PLAYER " + player.split("\\")[-1], fill=(255, 255, 255))
d.text((W + 8, 5), "REF " + ref.split("\\")[-1], fill=(255, 255, 255))
side.save(out + "_side.jpg", quality=88)
Image.blend(a, b, 0.5).save(out + "_blend.jpg", quality=88)
print("wrote", out + "_side.jpg", out + "_blend.jpg")
