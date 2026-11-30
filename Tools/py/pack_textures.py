"""Pack ambientCG sets into Unity-ready textures (URP/Lit layout).

For every set referenced in Tools/blender/material_table.json writes, under
UnityProject/Assets/_Game/Art/Textures/<Set>/ :
    <Set>_Base.jpg      sRGB colour (tint is applied by the Unity material, not baked)
    <Set>_MS.png        R = metallic, A = smoothness (= 1 - roughness)   [URP _MetallicGlossMap]
    <Set>_Normal.jpg    OpenGL normal map (Unity convention), imported as Normal map by TexturePostprocessor
Textures are downscaled to --size (default 2048). Skips work when outputs are newer than inputs.
"""
import argparse, json, os
from PIL import Image
import numpy as np

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
TABLE = os.path.join(ROOT, "Tools", "blender", "material_table.json")
SRC = os.path.join(ROOT, "ThirdParty", "ambientCG")
DST = os.path.join(ROOT, "UnityProject", "Assets", "_Game", "Art", "Textures")


def load(sid, kind, size, mode):
    p = os.path.join(SRC, sid, "%s_2K-JPG_%s.jpg" % (sid, kind))
    if not os.path.exists(p):
        return None
    im = Image.open(p).convert(mode)
    if im.width != size:
        im = im.resize((size, size), Image.LANCZOS)
    return im


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--size", type=int, default=2048)
    a = ap.parse_args()
    spec = json.load(open(TABLE, encoding="utf-8"))["materials"]
    sets = sorted({v["set"] for v in spec.values() if "set" in v})
    for sid in sets:
        out = os.path.join(DST, sid)
        os.makedirs(out, exist_ok=True)
        base = load(sid, "Color", a.size, "RGB")
        base.save(os.path.join(out, sid + "_Base.jpg"), quality=93)
        rough = load(sid, "Roughness", a.size, "L")
        metal = load(sid, "Metalness", a.size, "L")
        smooth = Image.fromarray((255 - np.asarray(rough)).astype(np.uint8)) if rough else Image.new("L", base.size, 90)
        if metal is None:
            metal = Image.new("L", base.size, 0)
        ms = Image.merge("RGBA", (metal, metal, metal, smooth))
        ms.save(os.path.join(out, sid + "_MS.png"))
        n = load(sid, "NormalGL", a.size, "RGB")
        if n:
            n.save(os.path.join(out, sid + "_Normal.jpg"), quality=95)
        print("packed", sid, "normal" if n else "NO-NORMAL", "metal-mean %.0f" % np.asarray(metal).mean(),
              "smooth-mean %.0f" % np.asarray(smooth).mean())


if __name__ == "__main__":
    main()
