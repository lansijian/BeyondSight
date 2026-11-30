"""BS_* materials for Blender, built from Tools/blender/material_table.json + ThirdParty/ambientCG.

    import bs_materials as bm
    bm.assign(obj, "BS_Stone")

Preview-quality only: FBX export drops node graphs. Unity rebuilds materials BY NAME from the same table,
so the material NAME on each face is what matters. UV0 must be in metres (bs_uv.box_uv_metres).
"""
import json
import os
import bpy

ROOT = os.environ.get("BS_ROOT") or os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
TABLE = json.load(open(os.path.join(ROOT, "Tools", "blender", "material_table.json"), encoding="utf-8"))["materials"]
TEX = os.path.join(ROOT, "ThirdParty", "ambientCG")


def _img(path, srgb):
    im = bpy.data.images.load(path, check_existing=True)
    im.colorspace_settings.name = "sRGB" if srgb else "Non-Color"
    return im


def get(role):
    if role in bpy.data.materials:
        return bpy.data.materials[role]
    spec = TABLE[role]
    m = bpy.data.materials.new(role)
    m.use_nodes = True
    nt = m.node_tree
    nodes, links = nt.nodes, nt.links
    nodes.clear()
    out = nodes.new("ShaderNodeOutputMaterial"); out.location = (700, 0)
    bsdf = nodes.new("ShaderNodeBsdfPrincipled"); bsdf.location = (400, 0)
    links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    if "set" in spec or "files" in spec:
        sid = spec.get("set")
        d = os.path.join(TEX, sid) if sid else None
        files = spec.get("files", {})   # {"Color": "ArtSource/Textures/x.png", "NormalGL": ..., "Roughness": ..., "Metalness": ..., "Emission": ...}

        def path(suffix):
            if suffix in files:
                p = os.path.join(ROOT, files[suffix])
                return p if os.path.exists(p) else None
            if not sid:
                return None
            p = os.path.join(d, "%s_2K-JPG_%s.jpg" % (sid, suffix))
            return p if os.path.exists(p) else None

        tc = nodes.new("ShaderNodeTexCoord"); tc.location = (-900, 0)
        mp = nodes.new("ShaderNodeMapping"); mp.location = (-700, 0)
        s = 1.0 / spec["tile_m"]
        mp.inputs["Scale"].default_value = (s, s, s)
        links.new(tc.outputs["UV"], mp.inputs["Vector"])

        def tex(suffix, srgb, y):
            p = path(suffix)
            if not p:
                return None
            t = nodes.new("ShaderNodeTexImage"); t.location = (-450, y)
            t.image = _img(p, srgb)
            links.new(mp.outputs["Vector"], t.inputs["Vector"])
            return t

        c = tex("Color", True, 300)
        if c:
            tint = spec.get("tint", [1, 1, 1])
            mix = nodes.new("ShaderNodeMix"); mix.location = (-150, 300)
            mix.data_type = "RGBA"; mix.blend_type = "MULTIPLY"
            mix.inputs[0].default_value = 1.0
            assert mix.inputs[6].type == "RGBA" and mix.inputs[7].type == "RGBA", "unexpected Mix socket layout"
            links.new(c.outputs["Color"], mix.inputs[6])
            mix.inputs[7].default_value = (tint[0], tint[1], tint[2], 1.0)
            links.new(mix.outputs[2], bsdf.inputs["Base Color"])
        r = tex("Roughness", False, 0)
        if r:
            links.new(r.outputs["Color"], bsdf.inputs["Roughness"])
        mt = tex("Metalness", False, -300)
        if mt:
            links.new(mt.outputs["Color"], bsdf.inputs["Metallic"])
        n = tex("NormalGL", False, -600)
        if n:
            nm = nodes.new("ShaderNodeNormalMap"); nm.location = (100, -600)
            links.new(n.outputs["Color"], nm.inputs["Color"])
            links.new(nm.outputs["Normal"], bsdf.inputs["Normal"])
        em = tex("Emission", True, -900)
        if em:
            links.new(em.outputs["Color"], bsdf.inputs["Emission Color"])
            bsdf.inputs["Emission Strength"].default_value = spec.get("emission_strength", 2.0)
    else:
        col = spec.get("color", [0.5, 0.5, 0.5])
        bsdf.inputs["Base Color"].default_value = (col[0], col[1], col[2], 1.0)
        bsdf.inputs["Roughness"].default_value = spec.get("roughness", 0.5)
        bsdf.inputs["Metallic"].default_value = spec.get("metallic", 0.0)
        if "emission" in spec:
            e = spec["emission"]
            bsdf.inputs["Emission Color"].default_value = (e[0], e[1], e[2], 1.0)
            bsdf.inputs["Emission Strength"].default_value = spec.get("emission_strength", 1.0)
        if "alpha" in spec:
            bsdf.inputs["Alpha"].default_value = spec["alpha"]
    return m


def assign(obj, role, slot=None):
    """Append (or replace slot) with the BS_* material."""
    m = get(role)
    if slot is None:
        obj.data.materials.append(m)
        return len(obj.data.materials) - 1
    obj.data.materials[slot] = m
    return slot


def all_roles():
    return sorted(TABLE.keys())
