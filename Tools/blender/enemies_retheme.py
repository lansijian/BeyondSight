"""Re-theme the Quaternius atlas mesh into BS_* material slots WITHOUT touching skinning.

Idea: the mesh is one texture atlas. Every UV island is one hand-painted part (a plate, a joint, a lens).
We (1) split the mesh into UV islands, (2) classify each island by the atlas colour it samples (orange trim,
painted shell, light panel, dark joint, black lens), (3) map the class + the bone region the island is skinned to
onto BS_Bronze / BS_DarkMetal / BS_Gold / BS_JadeGlow, (4) rewrite UV0 as box-UV in METRES (bs_uv) because the BS_*
tiling materials expect it. Vertex groups and the armature modifier are never touched, only face material indices
and UVs change, so the deformation is bit-identical.
"""
import colorsys
import math
import os

import bmesh
import bpy
import numpy as np

import enemies_lib as L

CLASSES = ["black", "dark", "light", "paint", "orange", "rust"]


def _atlas_pixels(mesh):
    im = mesh.data.materials[0].node_tree.nodes["Image Texture"].image
    w, h = im.size
    a = np.empty(w * h * 4, dtype=np.float32)
    im.pixels.foreach_get(a)
    return a.reshape(h, w, 4)[:, :, :3], w, h


def _rgb_class(rgb):
    r, g, b = [float(x) for x in rgb]
    h, s, v = colorsys.rgb_to_hsv(r, g, b)
    hd = h * 360.0
    if v < 0.16:
        return "black"
    if 12 <= hd <= 52 and s > 0.45:
        return "rust" if v < 0.46 else "orange"
    if s < 0.22:
        return "dark" if v < 0.55 else "light"
    return "paint"


def uv_islands(mesh):
    """Return face -> island id using shared UV coordinates across mesh edges."""
    me = mesh.data
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.faces.ensure_lookup_table()
    uvl = bm.loops.layers.uv.active
    parent = list(range(len(bm.faces)))

    def find(x):
        while parent[x] != x:
            parent[x] = parent[parent[x]]
            x = parent[x]
        return x

    for e in bm.edges:
        if len(e.link_faces) != 2:
            continue
        f0, f1 = e.link_faces
        ok = True
        for v in e.verts:
            l0 = next(l for l in f0.loops if l.vert == v)
            l1 = next(l for l in f1.loops if l.vert == v)
            if (l0[uvl].uv - l1[uvl].uv).length > 1e-5:
                ok = False
                break
        if ok:
            a, b = find(f0.index), find(f1.index)
            if a != b:
                parent[a] = b
    ids = np.array([find(i) for i in range(len(bm.faces))])
    cent = np.zeros((len(bm.faces), 2))
    for f in bm.faces:
        cent[f.index] = np.mean([l[uvl].uv for l in f.loops], axis=0)
    bm.free()
    _, inv = np.unique(ids, return_inverse=True)
    return inv, cent


def island_table(mesh):
    """Per island: face list, dominant colour class, class fractions, dominant bone, area, mean world position."""
    pix, W, H = _atlas_pixels(mesh)
    me = mesh.data
    isl, cent = uv_islands(mesh)
    vg_names = {g.index: g.name for g in mesh.vertex_groups}
    n_isl = isl.max() + 1
    face_class = []
    for fi in range(len(me.polygons)):
        u, v = cent[fi]
        x = int(np.clip(u * W, 2, W - 3))
        y = int(np.clip(v * H, 2, H - 3))
        patch = pix[y - 1:y + 2, x - 1:x + 2].reshape(-1, 3)
        face_class.append(_rgb_class(np.median(patch, axis=0)))
    face_class = np.array(face_class)
    # bone of each face = dominant vertex-group over its verts
    vb = []
    for v in me.vertices:
        if v.groups:
            g = max(v.groups, key=lambda t: t.weight)
            vb.append(vg_names[g.group])
        else:
            vb.append("")
    co = np.array([tuple(v.co) for v in me.vertices])
    table = []
    for k in range(n_isl):
        faces = np.where(isl == k)[0]
        cls = {c: float(np.mean(face_class[faces] == c)) for c in CLASSES}
        bones = {}
        area = 0.0
        pos = []
        for fi in faces:
            p = me.polygons[fi]
            area += p.area
            for vi in p.vertices:
                bones[vb[vi]] = bones.get(vb[vi], 0) + 1
                pos.append(co[vi])
        pos = np.array(pos)
        dom_bone = max(bones, key=bones.get) if bones else ""
        table.append({"id": int(k), "faces": faces.tolist(), "class": cls, "bone": dom_bone, "area": area,
                      "center": pos.mean(0).tolist(), "n": len(faces),
                      "dom": max(cls, key=cls.get)})
    return table, face_class


def bone_group(name):
    """Coarse body region of a bone name."""
    n = name.split(".")[0]
    if n in ("Head", "Neck"):
        return "head"
    if n in ("Chest", "Torso", "Body"):
        return "torso"
    if n in ("Shoulder", "UpperArm"):
        return "shoulder"
    if n in ("LowerArm",) or n.startswith(("Palm", "Pinky", "Ring", "Index", "Thumb")):
        return "hand"
    if n in ("UpperLeg", "MidLeg"):
        return "thigh"
    if n in ("LowerLeg", "FootBack", "Foot"):
        return "shin"
    return "other"
