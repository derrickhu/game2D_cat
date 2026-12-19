#!/usr/bin/env python3
"""Locked `hair_apricot` faceplate graft for all 10 Wave-2 heads (board #129).

Every Wave-2 head becomes the SAME round-faced girl wearing a different wig:
  Part A  exact hair_apricot faceplate (face, cheeks, chin, ears, UV2 UVFaceExpr) + a smooth round bald
          porcelain cranium that sits flush with the faceplate's forehead edge.
  Part B  sculpted hair + accessories shell from each Wave-2 head, re-aligned on CRANIUM landmarks
          (width / crown height / depth of the hair-coloured scalp only, never tails/buns/bows/crowns),
          with every Hunyuan face / ear / chin / neck triangle carved out and any hair that dips into the
          face or cranium pushed out with a soft falloff.
  Part C  one rigged HeroRig FBX + a fresh 1024² atlas:
            top 1024x640  = cleaned hair/accessory texture (Alpha = hair mask)
            bottom-left   = lossless re-baked hair_apricot face tile (Alpha = 0)
            bottom-right  = cranium skin swatch (Alpha = 0)
          <id>_expr.png is a byte copy of expr_hair_apricot.png (UV2 is identical).

Usage:
  Blender --background --python Tools/ai3d/graft_heads_faceplate.py -- --all
  Blender --background --python Tools/ai3d/graft_heads_faceplate.py -- --qa-only
"""
from __future__ import annotations

import argparse
import json
import math
import shutil
import sys
from pathlib import Path
from typing import Dict, List, Tuple

import bmesh
import bpy
import mathutils
import numpy as np
from mathutils.bvhtree import BVHTree

ROOT = Path(__file__).resolve().parents[2]
TOOLS = ROOT / "Tools" / "ai3d"
OUT_HY3D = TOOLS / "out_hy3d"
RES = ROOT / "Assets" / "DressSort" / "Resources" / "Dress3D"
ART_HEADS = ROOT / "Assets" / "DressSort" / "ArtCdn" / "Heads"
TMP = ROOT / "tmp"
LANDMARKS_FILE = OUT_HY3D / "hero_landmarks.json"
SRC_DIR = OUT_HY3D / "graft_src"   # pristine copies of the pre-graft Wave-2 head FBX + albedo

sys.path.insert(0, str(TOOLS))
import process_hy3d_assets as hy3d  # noqa: E402
import process_p1_heads as heads_mod  # noqa: E402

V = mathutils.Vector
HEADS = [(h[0], h[1], h[2]) for h in heads_mod.HEAD_SPECS]  # (id, long_hair, acc_mode)

# Atlas layout (UV space, v up)
HAIR_V0 = 0.375
FACE_TILE = (0.008, 0.008, 0.492, 0.367)   # u0, v0, u1, v1
SKIN_SWATCH_UV = (0.63, 0.19)              # front forehead of cranium (clean porcelain skin, A=0)
HAIR_SWATCH_UV = (0.87, 0.19)              # top/back scalp of cranium (dyeable hair cap, A=1)
FACE_PROJ_X = (-0.335, 0.335)
FACE_PROJ_Z = (0.795, 1.245)

# Cranium / compact inner scalp dome in hero space (strictly above chin Z=0.837!)
SC_C = V((0.0, 0.015, 1.125))
SC_RX, SC_RY_BACK, SC_RZ_TOP, SC_RZ_BOT = 0.242, 0.246, 0.262, 0.220   # bottom Z = 0.905 (> chin 0.837 + 6.8cm!)
# Backward-compat aliases used by egg_f
CR_C = SC_C
CR_RX, CR_RZ, CR_RY_BACK = SC_RX, SC_RZ_TOP, SC_RY_BACK


# -----------------------------------------------------------------------------
# helpers
# -----------------------------------------------------------------------------
def read_px(path: Path) -> np.ndarray:
    im = bpy.data.images.load(str(path), check_existing=False)
    im.colorspace_settings.name = "Non-Color"
    w, h = im.size
    px = np.empty(w * h * 4, np.float32)
    im.pixels.foreach_get(px)
    bpy.data.images.remove(im)
    return px.reshape(h, w, 4)  # bottom-up, raw stored (sRGB) values


def write_px(arr: np.ndarray, path: Path) -> None:
    h, w = arr.shape[:2]
    im = bpy.data.images.new(path.stem + "_w", width=w, height=h, alpha=True)
    im.colorspace_settings.name = "Non-Color"
    im.pixels.foreach_set(np.clip(arr, 0, 1).astype(np.float32).ravel())
    im.filepath_raw = str(path)
    im.file_format = "PNG"
    im.save()
    bpy.data.images.remove(im)


def sample_bilinear(px: np.ndarray, u: np.ndarray, v: np.ndarray) -> np.ndarray:
    h, w = px.shape[:2]
    x = np.clip(u * (w - 1), 0, w - 1)
    y = np.clip(v * (h - 1), 0, h - 1)
    x0, y0 = np.floor(x).astype(int), np.floor(y).astype(int)
    x1, y1 = np.minimum(x0 + 1, w - 1), np.minimum(y0 + 1, h - 1)
    fx, fy = (x - x0)[..., None], (y - y0)[..., None]
    return (px[y0, x0] * (1 - fx) * (1 - fy) + px[y0, x1] * fx * (1 - fy)
            + px[y1, x0] * (1 - fx) * fy + px[y1, x1] * fx * fy)


def import_mesh(fbx: Path) -> bpy.types.Object:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(fbx))
    obj = [o for o in bpy.context.scene.objects if o.type == "MESH"][0]
    return obj


def mesh_to_data(obj: bpy.types.Object, keep_uv2: bool) -> Dict:
    """World-space verts, faces, per-loop UV0 / UV2 lists."""
    me = obj.data
    mw = obj.matrix_world
    verts = np.array([tuple(mw @ v.co) for v in me.vertices], np.float64)
    uv0 = me.uv_layers.get("UVMap") or me.uv_layers[0]
    uv2 = me.uv_layers.get("UVFaceExpr")
    faces, fuv0, fuv2 = [], [], []
    for p in me.polygons:
        faces.append(tuple(me.loops[l].vertex_index for l in p.loop_indices))
        fuv0.append([tuple(uv0.data[l].uv) for l in p.loop_indices])
        if keep_uv2 and uv2 is not None:
            fuv2.append([tuple(uv2.data[l].uv) for l in p.loop_indices])
        else:
            fuv2.append([(0.0, 0.0)] * len(p.loop_indices))
    return {"verts": verts, "faces": faces, "uv0": fuv0, "uv2": fuv2}


def face_colors(data: Dict, px: np.ndarray) -> np.ndarray:
    us = np.array([sum(u for u, _ in f) / len(f) for f in data["uv0"]])
    vs = np.array([sum(v for _, v in f) / len(f) for f in data["uv0"]])
    return sample_bilinear(px, us, vs)


def face_centers(data: Dict) -> np.ndarray:
    v = data["verts"]
    return np.array([v[list(f)].mean(axis=0) for f in data["faces"]])


def subset(data: Dict, keep: np.ndarray) -> Dict:
    faces = [f for f, k in zip(data["faces"], keep) if k]
    used = sorted({i for f in faces for i in f})
    remap = {o: n for n, o in enumerate(used)}
    out = {
        "verts": data["verts"][used].copy(),
        "faces": [tuple(remap[i] for i in f) for f in faces],
        "uv0": [u for u, k in zip(data["uv0"], keep) if k],
        "uv2": [u for u, k in zip(data["uv2"], keep) if k],
    }
    if "_repaint" in data:
        out["_repaint"] = [r for r, k in zip(data["_repaint"], keep) if k]
    return out


def drop_small_islands(data: Dict, min_faces: int) -> Dict:
    n = len(data["faces"])
    vf: Dict[int, List[int]] = {}
    for fi, f in enumerate(data["faces"]):
        for vi in f:
            vf.setdefault(vi, []).append(fi)
    comp = [-1] * n
    cid = 0
    sizes = []
    for s in range(n):
        if comp[s] >= 0:
            continue
        stack = [s]
        comp[s] = cid
        cnt = 0
        while stack:
            fi = stack.pop()
            cnt += 1
            for vi in data["faces"][fi]:
                for nf in vf[vi]:
                    if comp[nf] < 0:
                        comp[nf] = cid
                        stack.append(nf)
        sizes.append(cnt)
        cid += 1
    keep = np.array([sizes[comp[i]] >= min_faces for i in range(n)])
    return subset(data, keep)


def boundary_verts(data: Dict) -> set:
    ec: Dict[Tuple[int, int], int] = {}
    for f in data["faces"]:
        for i in range(len(f)):
            e = tuple(sorted((f[i], f[(i + 1) % len(f)])))
            ec[e] = ec.get(e, 0) + 1
    return {v for e, c in ec.items() if c == 1 for v in e}


def egg_f(p: np.ndarray, ry_front: float) -> np.ndarray:
    d = p - np.array(SC_C)
    ry = np.where(d[:, 1] < 0, ry_front, SC_RY_BACK)
    rz = np.where(d[:, 2] >= 0, SC_RZ_TOP, SC_RZ_BOT)
    return np.sqrt((d[:, 0] / SC_RX) ** 2 + (d[:, 1] / ry) ** 2 + (d[:, 2] / rz) ** 2)


def _laplacian_smooth(verts: np.ndarray, faces: List[Tuple[int, ...]], weights: np.ndarray,
                      iters: int = 10, strength: float = 0.55) -> np.ndarray:
    nbr: Dict[int, List[int]] = {}
    for f in faces:
        n = len(f)
        for k in range(n):
            a, b = f[k], f[(k + 1) % n]
            nbr.setdefault(a, []).append(b)
            nbr.setdefault(b, []).append(a)
    nbr_uniq = {i: list(set(ns)) for i, ns in nbr.items()}
    v = verts.copy()
    active = np.nonzero(weights > 1e-4)[0]
    for _ in range(iters):
        nv = v.copy()
        for i in active:
            ns = nbr_uniq.get(int(i))
            if not ns:
                continue
            avg = v[ns].mean(axis=0)
            s = float(weights[i]) * strength
            nv[i] = v[i] * (1.0 - s) + avg * s
        v = nv
    return v


# -----------------------------------------------------------------------------
# Part A — 100% WATERTIGHT closed hair_apricot base head (0 triangles deleted!)
# -----------------------------------------------------------------------------
def build_faceplate() -> Tuple[Dict, Dict, float, np.ndarray, Tuple[float, float, float]]:
    """Build TWO views of hair_apricot:
      1) `face_bake`: original front skin-only faces (A<0.5, Z<1.18) solely for lossless face_tile baking;
      2) `base_head`: the ENTIRE watertight hair_apricot mesh (all 5400 faces, 0 open forehead/chin cuts!),
         with 100% of face/cheeks/chin/eyes/mouth/neck frozen verbatim and ONLY old hair/bangs/ponytail/clip
         smoothly deflated onto a compact bald scalp dome (bottom Z=0.905, 6.8cm above chin).
    """
    obj = import_mesh(RES / "Models" / "hair_apricot.fbx")
    data = mesh_to_data(obj, keep_uv2=True)
    apx = read_px(RES / "Textures" / "hair_apricot.png")
    col = face_colors(data, apx)
    c = face_centers(data)
    A = col[:, 3]
    X, Y, Z = c[:, 0], c[:, 1], c[:, 2]

    # 1) Pure skin subset ONLY for lossless face_tile baking (never exported as an open mesh!)
    keep_bake = (A < 0.5) & (Z < 1.18)
    face_bake = drop_small_islands(subset(data, keep_bake), 30)

    # Skin swatch colour: bright forehead / cheek skin median
    sk = (A < 0.5) & (Z > 0.98) & (Z < 1.10) & (np.abs(X) < 0.16) & (Y < -0.18)
    lum = 0.299 * col[:, 0] + 0.587 * col[:, 1] + 0.114 * col[:, 2]
    sk &= lum > 0.80
    skin_rgb = tuple(np.median(col[sk, :3], axis=0)) if sk.sum() > 5 else (0.95, 0.89, 0.86)
    build_face_window(data, A)

    # 2) Compute per-vertex alpha on the FULL watertight hair_apricot mesh
    pv = data["verts"].copy()
    n_v = len(pv)
    va = np.zeros(n_v, np.float64)
    vc = np.zeros(n_v, np.float64)
    for fi, f in enumerate(data["faces"]):
        for vi in f:
            va[vi] += A[fi]
            vc[vi] += 1.0
    va /= np.maximum(vc, 1.0)

    # Fit smooth forehead front radius seamlessly to hair_apricot's upper forehead (Z in [1.06, 1.15])
    ry_list = []
    for i in range(n_v):
        if va[i] >= 0.5 or abs(pv[i, 0]) > 0.20 or pv[i, 1] > -0.12 or pv[i, 2] < 1.04 or pv[i, 2] > 1.16:
            continue
        d = pv[i] - np.array(SC_C)
        rz = SC_RZ_TOP if d[2] >= 0 else SC_RZ_BOT
        rem = 1.0 - (d[0] / SC_RX) ** 2 - (d[2] / rz) ** 2
        if rem > 0.08 and d[1] < 0:
            ry_list.append(abs(d[1]) / math.sqrt(rem))
    ry_front = float(np.percentile(ry_list, 20)) * 0.985 if ry_list else 0.255

    # Freeze mask: 100% of visible face, eyes, cheeks, mouth, chin, lower forehead, and neck socket
    vx, vy, vz = pv[:, 0], pv[:, 1], pv[:, 2]
    is_clip_v = (vx < -0.115) & (vy < -0.09) & (vz > 1.095) & (vz < 1.24)
    is_neck_v = (vz < 0.875) & (np.abs(vx) < 0.13) & (vy < 0.065)
    is_frozen = (((va < 0.45) & ~is_clip_v & (vz < 1.148) & (np.abs(vx) < 0.262)) | is_neck_v)

    # Deflate weight: 0 on frozen face/chin/neck, smoothly ramping to 1 on old hair/bangs/ponytail/clip/ears
    w_def = (~is_frozen).astype(np.float64)
    # Build adjacency to soften the hairline transition over 3 rings WITHOUT ever moving frozen face/eye/chin verts
    nbr: Dict[int, List[int]] = {}
    for f in data["faces"]:
        m = len(f)
        for k in range(m):
            a, b = f[k], f[(k + 1) % m]
            nbr.setdefault(a, []).append(b)
            nbr.setdefault(b, []).append(a)
    nbr_uniq = {i: list(set(ns)) for i, ns in nbr.items()}
    # Hard pin strictly on face features (eyes, eyebrows Z<=1.105, blush, mouth, chin, neck)
    # while letting upper forehead (Z in [1.115, 1.18]) blend glass-smoothly into the compact bald dome!
    hard_pin = (((va < 0.45) & ~is_clip_v & (vz < 1.112) & (np.abs(vx) < 0.255)) | is_neck_v)
    for _ in range(5):
        nw = w_def.copy()
        for i in range(n_v):
            if hard_pin[i]:
                nw[i] = 0.0
                continue
            ns = nbr_uniq.get(i)
            if ns:
                nw[i] = 0.45 * w_def[i] + 0.55 * float(w_def[ns].mean())
        w_def = nw
    w_def[hard_pin] = 0.0

    # Target position for deflated vertices: compact smooth bald dome tucked cleanly inside every Wave-2 wig
    center = np.array(SC_C, dtype=np.float64)
    d = pv - center
    ry_v = np.where(d[:, 1] < 0, ry_front, SC_RY_BACK)
    rz_v = np.where(d[:, 2] >= 0, SC_RZ_TOP, SC_RZ_BOT)
    ef = np.sqrt((d[:, 0] / SC_RX) ** 2 + (d[:, 1] / ry_v) ** 2 + (d[:, 2] / rz_v) ** 2)
    # Pull protruding hair/ponytail/clip onto ef = 0.99 (and lift dangling ponytail verts above bottom of dome!)
    scale_proj = np.where(ef > 0.99, 0.99 / np.maximum(ef, 1e-4), 1.0)
    target = center + d * scale_proj[:, None]
    # Specifically pull hair_apricot's low left ponytail & hanging side-lock tips UP & INWARD inside the compact dome
    # (prevents any hanging side-lock tip at X=±0.17, Z=0.84 from folding over itself!)
    low_hair = (va >= 0.45) & (vz < 0.98) & ~is_neck_v
    if low_hair.any():
        dl = target[low_hair] - center
        dl[:, 0] *= 0.82
        dl[:, 1] = np.maximum(dl[:, 1], 0.03)    # pull cleanly behind front cheek plane
        dl[:, 2] = np.maximum(dl[:, 2], -0.155)  # Z >= 0.970 (13cm above chin!)
        ry_l = np.where(dl[:, 1] < 0, ry_front, SC_RY_BACK)
        rz_l = np.where(dl[:, 2] >= 0, SC_RZ_TOP, SC_RZ_BOT)
        ef_l = np.sqrt((dl[:, 0] / SC_RX) ** 2 + (dl[:, 1] / ry_l) ** 2 + (dl[:, 2] / rz_l) ** 2)
        target[low_hair] = center + dl * np.minimum(1.0, 0.88 / np.maximum(ef_l, 1e-4))[:, None]

    new_v = pv * (1.0 - w_def[:, None]) + target * w_def[:, None]
    # Multi-pass Laplacian relaxation on deflated scalp ONLY (silky-smooth round forehead & dome, 0 creases!)
    for _ in range(3):
        new_v = _laplacian_smooth(new_v, data["faces"], w_def, iters=5, strength=0.55)
        # Keep deflated scalp smoothly inside compact dome (never bulging out into bangs or below chin)
        dd = new_v - center
        ry_d = np.where(dd[:, 1] < 0, ry_front, SC_RY_BACK)
        rz_d = np.where(dd[:, 2] >= 0, SC_RZ_TOP, SC_RZ_BOT)
        ef_d = np.sqrt((dd[:, 0] / SC_RX) ** 2 + (dd[:, 1] / ry_d) ** 2 + (dd[:, 2] / rz_d) ** 2)
        over = (w_def > 0.25) & (ef_d > 1.005)
        if over.any():
            new_v[over] = center + dd[over] * (0.995 / ef_d[over, None])

    # Iron out hair_apricot's faint straight-bang crease along the upper forehead (Z in [1.115, 1.23])
    # so open center-parted styles (princess_bow) reveal a 100% baby-smooth porcelain forehead!
    w_fore = np.where((new_v[:, 2] > 1.115) & (new_v[:, 2] < 1.24) & (new_v[:, 1] < -0.04) & (np.abs(new_v[:, 0]) < 0.23), 0.75, 0.0)
    w_fore[hard_pin] = 0.0
    new_v = _laplacian_smooth(new_v, data["faces"], w_fore, iters=10, strength=0.55)

    # UV0 on watertight base head: front hemisphere maps smoothly into FACE_TILE (skin->hair cap seamlessly),
    # back hemisphere maps directly to dyeable HAIR_SWATCH_UV. Zero UV2 on deflated scalp above eyes!
    new_uv0, new_uv2 = [], []
    for f, u2 in zip(data["faces"], data["uv2"]):
        fc = new_v[list(f)].mean(axis=0)
        if fc[1] < 0.02:
            new_uv0.append([face_new_uv(new_v[vi]) for vi in f])
        else:
            new_uv0.append([HAIR_SWATCH_UV] * len(f))
        if fc[1] < -0.02 and fc[2] < 1.135 and abs(fc[0]) < 0.26:
            new_uv2.append(u2)
        else:
            new_uv2.append([(0.0, 0.0)] * len(f))

    base_head = {
        "verts": new_v,
        "faces": data["faces"],
        "uv0": new_uv0,
        "uv2": new_uv2,
        "vcol_r": np.ones(n_v, np.float32),
    }
    print(f"🧩 watertight base_head verts={n_v} faces={len(base_head['faces'])} "
          f"frozen={int(hard_pin.sum())} ry_front={ry_front:.3f} skin={np.round(skin_rgb, 3)} "
          f"window_cells={int(FACE_WIN['mask'].sum())}")
    return base_head, face_bake, ry_front, apx, skin_rgb


FACE_WIN: Dict = {}


def build_face_window(data: Dict, alpha: np.ndarray, step: float = 0.004) -> None:
    """Front-view (XZ) mask of where hair_apricot itself shows SKIN: ray-cast apricot from the front; the first hit
    decides skin (texel alpha < 0.5) vs hair. Wave-2 skin inside this window is carved (apricot face shows);
    Wave-2 skin outside it (side cheeks / ears that apricot covers with locks) is KEPT and repainted as hair."""
    bvh = BVHTree.FromPolygons([tuple(p) for p in data["verts"]], [tuple(f) for f in data["faces"]])
    xs = np.arange(-0.46, 0.46 + 1e-9, step)
    zs = np.arange(0.68, 1.40 + 1e-9, step)
    m = np.zeros((len(zs), len(xs)), bool)
    for zi, z in enumerate(zs):
        for xi, x in enumerate(xs):
            loc, _, idx, _ = bvh.ray_cast(V((x, -2.0, z)), V((0.0, 1.0, 0.0)))
            if idx is not None and alpha[idx] < 0.5:
                m[zi, xi] = True
    # 1-cell dilation so carved edges tuck under the faceplate border instead of leaving skin slivers
    d = m.copy()
    d[1:] |= m[:-1]; d[:-1] |= m[1:]; d[:, 1:] |= m[:, :-1]; d[:, :-1] |= m[:, 1:]
    FACE_WIN.update({"mask": d, "x0": xs[0], "z0": zs[0], "step": step})


def in_face_window(X: np.ndarray, Z: np.ndarray) -> np.ndarray:
    m, s = FACE_WIN["mask"], FACE_WIN["step"]
    xi = np.round((X - FACE_WIN["x0"]) / s).astype(int)
    zi = np.round((Z - FACE_WIN["z0"]) / s).astype(int)
    ok = (xi >= 0) & (xi < m.shape[1]) & (zi >= 0) & (zi < m.shape[0])
    out = np.zeros(len(X), bool)
    out[ok] = m[zi[ok], xi[ok]]
    return out


def bake_face_tile(face: Dict, apx: np.ndarray, skin_rgb, W: int = 1024, H: int = 768) -> np.ndarray:
    """Rasterise the faceplate into the front-projected tile, sampling hair_apricot.png losslessly."""
    tile = np.zeros((H, W, 3), np.float32)
    tile[:] = skin_rgb
    zbuf = np.full((H, W), 1e9, np.float32)
    filled = np.zeros((H, W), bool)
    pv = face["verts"]
    x0, x1 = FACE_PROJ_X
    z0, z1 = FACE_PROJ_Z
    for f, uvs in zip(face["faces"], face["uv0"]):
        for k in range(1, len(f) - 1):
            tri = (0, k, k + 1)
            P = [pv[f[t]] for t in tri]
            T = [uvs[t] for t in tri]
            sx = [(p[0] - x0) / (x1 - x0) * (W - 1) for p in P]
            sy = [(p[2] - z0) / (z1 - z0) * (H - 1) for p in P]
            minx, maxx = max(0, int(math.floor(min(sx)))), min(W - 1, int(math.ceil(max(sx))))
            miny, maxy = max(0, int(math.floor(min(sy)))), min(H - 1, int(math.ceil(max(sy))))
            if maxx < minx or maxy < miny:
                continue
            det = (sy[1] - sy[2]) * (sx[0] - sx[2]) + (sx[2] - sx[1]) * (sy[0] - sy[2])
            if abs(det) < 1e-9:
                continue
            xs = np.arange(minx, maxx + 1, dtype=np.float32)[None, :]
            ys = np.arange(miny, maxy + 1, dtype=np.float32)[:, None]
            w0 = ((sy[1] - sy[2]) * (xs - sx[2]) + (sx[2] - sx[1]) * (ys - sy[2])) / det
            w1 = ((sy[2] - sy[0]) * (xs - sx[2]) + (sx[0] - sx[2]) * (ys - sy[2])) / det
            w2 = 1.0 - w0 - w1
            ins = (w0 >= -0.01) & (w1 >= -0.01) & (w2 >= -0.01)
            if not ins.any():
                continue
            iy, ix = np.where(ins)
            a, b, cc = w0[iy, ix], w1[iy, ix], w2[iy, ix]
            depth = a * P[0][1] + b * P[1][1] + cc * P[2][1]
            gy, gx = miny + iy, minx + ix
            front = depth < zbuf[gy, gx]
            gy, gx, a, b, cc, depth = gy[front], gx[front], a[front], b[front], cc[front], depth[front]
            u = a * T[0][0] + b * T[1][0] + cc * T[2][0]
            v = a * T[0][1] + b * T[1][1] + cc * T[2][1]
            tile[gy, gx] = sample_bilinear(apx, u, v)[:, :3]
            zbuf[gy, gx] = depth
            filled[gy, gx] = True
    # dilate filled colours a few px into the empty margin (mip safety)
    for _ in range(6):
        nb = np.zeros_like(tile)
        cnt = np.zeros((H, W, 1), np.float32)
        for dy, dx in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            sh = np.roll(np.roll(tile * filled[..., None], dy, 0), dx, 1)
            sf = np.roll(np.roll(filled, dy, 0), dx, 1)[..., None].astype(np.float32)
            nb += sh
            cnt += sf
        grow = (~filled) & (cnt[..., 0] > 0)
        tile[grow] = (nb[grow] / cnt[grow])
        filled |= grow
    # Smoothly clean hair_apricot's faint straight-bang shadow at the top of the forehead (Z > 1.135)
    # so open center-parted styles (princess_bow) show 100% spotless luminous porcelain skin!
    ys_z = z0 + ((np.arange(H) + 0.5) / H) * (z1 - z0)
    xs_x = x0 + ((np.arange(W) + 0.5) / W) * (x1 - x0)
    t_fore = np.clip((ys_z - 1.130) / 0.035, 0.0, 1.0)[:, None] * (np.abs(xs_x) < 0.24)[None, :]
    skin_arr = np.array(skin_rgb, dtype=np.float32)[None, None, :]
    tile = tile * (1.0 - t_fore[..., None]) + skin_arr * t_fore[..., None]
    # 2x2 down-sample -> 512x384
    return 0.25 * (tile[0::2, 0::2] + tile[1::2, 0::2] + tile[0::2, 1::2] + tile[1::2, 1::2])


def face_new_uv(p) -> Tuple[float, float]:
    u0, v0, u1, v1 = FACE_TILE
    fu = (p[0] - FACE_PROJ_X[0]) / (FACE_PROJ_X[1] - FACE_PROJ_X[0])
    fv = (p[2] - FACE_PROJ_Z[0]) / (FACE_PROJ_Z[1] - FACE_PROJ_Z[0])
    return (u0 + (u1 - u0) * min(max(fu, 0), 1), v0 + (v1 - v0) * min(max(fv, 0), 1))


def build_cranium(ry_front: float, nu: int = 32, nv: int = 18) -> Dict:
    verts, faces = [], []
    top = len(verts); verts.append((CR_C.x, CR_C.y, CR_C.z + CR_RZ))
    rings = []
    for iv in range(1, nv):
        phi = math.pi * iv / nv
        ring = []
        for iu in range(nu):
            th = 2 * math.pi * iu / nu
            x = math.sin(phi) * math.sin(th)
            y = -math.sin(phi) * math.cos(th)
            z = math.cos(phi)
            ry = ry_front if y < 0 else CR_RY_BACK
            ring.append(len(verts))
            verts.append((CR_C.x + x * CR_RX, CR_C.y + y * ry, CR_C.z + z * CR_RZ))
        rings.append(ring)
    bot = len(verts); verts.append((CR_C.x, CR_C.y, CR_C.z - CR_RZ))
    for iu in range(nu):
        ju = (iu + 1) % nu
        faces.append((top, rings[0][ju], rings[0][iu]))
        faces.append((bot, rings[-1][iu], rings[-1][ju]))
    for iv in range(len(rings) - 1):
        for iu in range(nu):
            ju = (iu + 1) % nu
            faces.append((rings[iv][iu], rings[iv][ju], rings[iv + 1][ju], rings[iv + 1][iu]))
    v_arr = np.array(verts)
    eye_z = heads_mod.REF_CHIN_Z + heads_mod.REF_EYE_CHIN_SPAN
    fuv0 = []
    for f in faces:
        fc = v_arr[list(f)].mean(axis=0)
        # Front forehead behind bangs uses clean porcelain skin swatch (A=0); top/back/sides use dyeable hair cap (A=1)
        is_front_forehead = (fc[1] < -0.06) and (abs(fc[0]) < 0.23) and (fc[2] < eye_z + 0.145)
        uvp = SKIN_SWATCH_UV if is_front_forehead else HAIR_SWATCH_UV
        fuv0.append([uvp] * len(f))
    return {"verts": v_arr, "faces": faces,
            "uv0": fuv0, "uv2": [[(0.0, 0.0)] * len(f) for f in faces]}


# -----------------------------------------------------------------------------
# Part B — hair shell
# -----------------------------------------------------------------------------
def scalp_metrics(verts: np.ndarray, col_v: np.ndarray, eye_z: float) -> Dict[str, float]:
    """Cranium landmarks measured on hair-coloured vertices only (excludes tails/buns/bows/crowns)."""
    hair = col_v[:, 3] > 0.5
    X, Y, Z = verts[:, 0], verts[:, 1], verts[:, 2]
    band = hair & (np.abs(Z - (eye_z + 0.10)) < 0.03) & (np.abs(Y) < 0.20)
    width = float(np.percentile(X[band], 97) - np.percentile(X[band], 3)) if band.sum() > 10 else 0.60
    top = hair & (np.abs(X) < 0.10) & (np.abs(Y) < 0.12)
    crown = float(np.percentile(Z[top], 99)) if top.sum() > 10 else eye_z + 0.40
    dband = hair & (np.abs(Z - (eye_z + 0.14)) < 0.03) & (np.abs(X) < 0.10)
    back = float(np.percentile(Y[dband], 98)) if dband.sum() > 5 else 0.30
    return {"width": width, "crown": crown - eye_z, "back": back}


def build_hair_shell(hid: str, acc_mode: str, ref: Dict[str, float], face: Dict, ry_front: float) -> Tuple[Dict, np.ndarray, Dict]:
    obj = import_mesh(SRC_DIR / f"{hid}.fbx")
    data = mesh_to_data(obj, keep_uv2=False)
    hpx = read_px(SRC_DIR / f"{hid}_albedo.png")
    eye_z = heads_mod.REF_CHIN_Z + heads_mod.REF_EYE_CHIN_SPAN
    anchor = np.array([0.0, heads_mod.REF_FRONT_Y, eye_z])

    # per-vertex colour (average of incident face samples)
    fcol = face_colors(data, hpx)
    vcol = np.zeros((len(data["verts"]), 4))
    vcnt = np.zeros(len(data["verts"]))
    for fi, f in enumerate(data["faces"]):
        for vi in f:
            vcol[vi] += fcol[fi]
            vcnt[vi] += 1
    vcol /= np.maximum(vcnt, 1)[:, None]

    m = scalp_metrics(data["verts"], vcol, eye_z)
    sx = float(np.clip(ref["width"] / max(m["width"], 1e-3), 0.95, 1.40))
    sz = float(np.clip(ref["crown"] / max(m["crown"], 1e-3), 0.95, 1.40))
    sy = float(np.clip((ref["back"] - anchor[1]) / max(m["back"] - anchor[1], 1e-3), 0.95, 1.40))
    S = np.array([sx, sy, sz])
    data["verts"] = anchor + (data["verts"] - anchor) * S

    # ---- carve out the Hunyuan face / ears / chin / neck
    c = face_centers(data)
    X, Y, Z = c[:, 0], c[:, 1], c[:, 2]
    R, G, B, A = fcol[:, 0], fcol[:, 1], fcol[:, 2], fcol[:, 3]
    lum = 0.299 * R + 0.587 * G + 0.114 * B
    rb, gb = R - B, G - B
    nonhair = A < 0.5
    skinlike = (lum > 0.62) & (rb > 0.025) & (rb < 0.20) & (gb > -0.02) & (gb < 0.11)
    chin_z = heads_mod.REF_CHIN_Z
    front_zone = (np.abs(X) < 0.235) & (Y < -0.10) & (Z > chin_z - 0.06) & (Z < eye_z + 0.085)
    face_zone = (np.abs(X) < 0.44) & (Y < 0.14) & (Z > chin_z - 0.10) & (Z < eye_z + 0.13)
    neck = (Z < chin_z + 0.01) & (np.abs(X) < 0.16) & (Y < 0.08)
    protect = np.zeros_like(nonhair)
    if acc_mode == "white_clip":
        protect = (X < -0.12) & (Y < -0.08) & (Z > 1.08) & (Z < 1.30) & (lum > 0.60)
    elif acc_mode == "white_ties":
        protect = (Z < chin_z - 0.03) & (np.abs(X) > 0.14)
    delete = np.zeros_like(nonhair)
    # Hunyuan skin texels: soft hair mask sometimes flagged them as HAIR (alpha=1). Orange hair is saturated
    # (sat ~0.45) while baked skin is light + low-saturation warm (sat ~0.21, G>B) -> multi-sample each face
    # (centroid + 3 pulled-in corners); >= 2 of 4 skin samples = skin face.
    pale_votes = np.zeros(len(data["faces"]), np.int32)
    for s in face_samples(data, hpx):
        pale_votes += skin_texel_mask(s).astype(np.int32)
    skinish = (pale_votes >= 2) | (nonhair & (skinlike | skin_texel_mask(fcol)))
    # (1) inside apricot's own visible-skin window (front view) + high centre forehead parting:
    #     tuck EVERY Hunyuan face/skin triangle deep INSIDE the closed skull (0 deletion = 100% watertight!)
    inwin = in_face_window(X, Z) & (Y < -0.03)
    in_parting_skin = (np.abs(X) < 0.16) & (Y < -0.05) & (Z > eye_z + 0.06) & (Z < eye_z + 0.205) & nonhair & (skinlike | skin_texel_mask(fcol))
    delete |= ((nonhair | skinish) & inwin & ~protect) | (in_parting_skin & ~protect)
    # (1b) UNCONDITIONALLY tuck Hunyuan's dark brown eyes/pupils/eyelashes/mouth inside the central eye-cheek core
    #      (Hunyuan's dark irises have low luma & alpha>=0.5, so skinish alone misses them -> caused 2 tiny floating eye triangles!)
    eye_mouth_core = (np.abs(X) < 0.185) & (Z > chin_z - 0.01) & (Z < eye_z + 0.045) & (Y < -0.08) & inwin
    delete |= eye_mouth_core & ~protect
    # (2) Hunyuan neck / under-chin skin (pulled UP & BACK inside the skull, never leaving an open hollow back-hair cavity!)
    delete |= skinish & ~protect & (((Z < chin_z + 0.025) & (np.abs(X) < 0.24) & (Y < 0.12)) | (Z < chin_z - 0.04))
    # (3) deep interior triangles
    inside = egg_f(c, ry_front) < 0.92
    delete |= inside & (np.abs(X) < 0.22)

    # (4) Absorb any tiny disconnected ~delete islands (< 80 faces, e.g. leftover Hunyuan iris/brow specks inside the face)
    #     into `delete` (tuck) so ZERO floating specks ever remain across her face or eyes!
    vf_d: Dict[int, List[int]] = {}
    for fi, f in enumerate(data["faces"]):
        if not delete[fi]:
            for vi in f:
                vf_d.setdefault(vi, []).append(fi)
    comp_d = np.full(len(data["faces"]), -1, np.int32)
    cid_d = 0
    csizes = []
    for s in range(len(data["faces"])):
        if delete[s] or comp_d[s] >= 0:
            continue
        st = [s]; comp_d[s] = cid_d; cnt = 0
        while st:
            fi = st.pop(); cnt += 1
            for vi in data["faces"][fi]:
                for nf in vf_d.get(vi, ()):
                    if comp_d[nf] < 0:
                        comp_d[nf] = cid_d; st.append(nf)
        csizes.append(cnt); cid_d += 1
    for fi in range(len(data["faces"])):
        if comp_d[fi] >= 0 and csizes[comp_d[fi]] < 80:
            delete[fi] = True

    parting = (np.abs(X) < 0.16) & (Y < -0.02) & (Z < eye_z + 0.22)   # front crown / centre parting
    crown_acc = acc_mode in ("flower_wreath", "cyan_headband")       # pastel band across the front crown
    if crown_acc:
        # Still allow repainting pale stray skin flecks on lower bangs (Z < eye_z + 0.13), well below crown headband/wreath!
        parting = (np.abs(X) < 0.22) & (Y < -0.02) & (Z < eye_z + 0.13)
    repaint_f = skinish & ~delete & ((Z < eye_z + 0.16) | parting)
    fsat = np.max(fcol[:, :3], 1) - np.min(fcol[:, :3], 1)
    repaint_f |= nonhair & ~delete & ~protect & parting & (Z > eye_z + 0.04) & (fsat < 0.36) & (lum > 0.40)

    # Keep 100% of the watertight Hunyuan hair shell (0 triangles deleted -> 0 open boundaries -> 0 exposed backfaces!)
    hair = {
        "verts": data["verts"].copy(),
        "faces": list(data["faces"]),
        "uv0": [list(u) for u in data["uv0"]],
        "uv2": [list(u) for u in data["uv2"]],
    }
    n_v = len(hair["verts"])
    tuck_f = delete.copy()

    # Classify vertices: pure_tuck (all incident faces are tuck_f) vs rim/hair (touches >=1 kept hair face)
    v_tot = np.zeros(n_v, np.int32)
    v_tuck = np.zeros(n_v, np.int32)
    for fi, f in enumerate(hair["faces"]):
        t = 1 if tuck_f[fi] else 0
        for vi in f:
            v_tot[vi] += 1
            v_tuck[vi] += t
    pure_tuck = (v_tot > 0) & (v_tuck == v_tot)
    rim_vert = (v_tuck > 0) & (v_tuck < v_tot)

    # UV repaint masks computed ONLY on kept (non-tuck) hair faces
    rp = [hair["uv0"][i] for i in np.nonzero(repaint_f)[0]]
    hair["_cheek_uvmask"] = raster_uv_mask(rp, hpx.shape[0], hpx.shape[1], dilate=2)
    hc = face_centers(hair)
    top = [hair["uv0"][i] for i in np.nonzero((~tuck_f) & (hc[:, 2] > eye_z + 0.16) & (crown_acc | ~((np.abs(hc[:, 0]) < 0.16) & (hc[:, 1] < -0.02)
                                                                         & (hc[:, 2] < eye_z + 0.22))))[0]]
    top_m = raster_uv_mask(top, hpx.shape[0], hpx.shape[1], dilate=1)
    hair["_cheek_uvmask"] |= skin_texel_mask(hpx) & ~top_m
    hv = np.zeros(len(hair["faces"]), np.int32)
    for s in face_samples(hair, hpx):
        hv += ((s[:, 3] >= 0.5) & ~skin_texel_mask(s) & ~pale_texel_mask(s)).astype(np.int32)
    hf = [hair["uv0"][i] for i in np.nonzero((~tuck_f) & (hv >= 3))[0]]
    hm = raster_uv_mask(hf, hpx.shape[0], hpx.shape[1], dilate=1)
    hair["_cheek_uvmask"] |= hm & ((hpx[..., 3] < 0.5) | pale_texel_mask(hpx))
    info_repaint = len(rp)

    # ---- Step 1: push NON-tuck hair vertices out of the closed base_head with a soft falloff
    pv = hair["verts"].copy()
    disp = np.zeros_like(pv)
    f_val = egg_f(pv, ry_front)
    clear = 1.035
    ins = (~pure_tuck) & (f_val < clear)
    if ins.any():
        d = pv[ins] - np.array(SC_C)
        disp[ins] = d * (clear / np.maximum(f_val[ins, None], 1e-4) - 1.0)
    fp = face["verts"]
    bvh = BVHTree.FromPolygons([tuple(p) for p in fp], [tuple(ff) for ff in face["faces"]])
    for i, p in enumerate(pv):
        if pure_tuck[i]:
            continue
        if p[1] > 0.03 or p[2] > eye_z + 0.19 or p[2] < chin_z - 0.08:
            continue
        loc, nrm, _, dist = bvh.find_nearest(V(p + disp[i]))
        if loc is None or dist > 0.05:
            continue
        if nrm.y > 0.2:          # only front-facing / side head surfaces
            continue
        sd = (V(p + disp[i]) - loc).dot(nrm)
        if sd < 0.005:
            disp[i] += np.array(nrm) * (0.005 - sd)
    # Smooth push-out over non-tuck neighbours
    nbr: Dict[int, set] = {}
    for ff in hair["faces"]:
        for k in range(len(ff)):
            a, b = ff[k], ff[(k + 1) % len(ff)]
            nbr.setdefault(a, set()).add(b)
            nbr.setdefault(b, set()).add(a)
    for _ in range(4):
        nd = disp.copy()
        for i, ns in nbr.items():
            if pure_tuck[i]:
                continue
            valid = [j for j in ns if not pure_tuck[j]]
            if not valid:
                continue
            avg = disp[valid].mean(axis=0)
            mag_i, mag_a = np.linalg.norm(disp[i]), np.linalg.norm(avg)
            nd[i] = disp[i] if mag_i >= mag_a else disp[i] * 0.4 + avg * 0.6
        disp = nd
    pv = pv + disp

    # ---- Step 2: tuck pure_tuck vertices (Hunyuan face/neck) cleanly DEEP INSIDE the closed skull cavity!
    # Core strictly inside apricot_base_head: X in [-0.15, 0.15], Y in [-0.06, 0.15], Z in [0.94, 1.22]
    # (10cm above chin Z=0.837, 22cm behind front face Y=-0.28, cleanly behind neck Y=+0.037!)
    core_c = np.array([0.0, 0.055, 1.085], dtype=np.float64)
    core_r = np.array([0.145, 0.105, 0.135], dtype=np.float64)
    if pure_tuck.any():
        dt = pv[pure_tuck] - core_c
        # Push front-facing Hunyuan face back toward +Y inside the core, and lift under-chin neck UP to Z>=0.95
        dt[:, 1] = np.maximum(dt[:, 1], -0.05)   # Y >= +0.005
        dt[:, 2] = np.maximum(dt[:, 2], -0.125)  # Z >= 0.960 (12cm above chin!)
        ef_c = np.sqrt(np.sum((dt / core_r) ** 2, axis=1))
        pv[pure_tuck] = core_c + dt * np.minimum(1.0, 0.88 / np.maximum(ef_c, 1e-4))[:, None]
        # Smooth ONLY pure_tuck vertices so inward bang/neck lips form a silky smooth solid PVC wig underside
        pv = _laplacian_smooth(pv, hair["faces"], pure_tuck.astype(np.float64), iters=8, strength=0.60)
        # Re-clamp pure_tuck safely inside core after smoothing
        dt2 = pv[pure_tuck] - core_c
        dt2[:, 1] = np.maximum(dt2[:, 1], -0.06)
        dt2[:, 2] = np.maximum(dt2[:, 2], -0.135)
        ef_c2 = np.sqrt(np.sum((dt2 / core_r) ** 2, axis=1))
        pv[pure_tuck] = core_c + dt2 * np.minimum(1.0, 0.92 / np.maximum(ef_c2, 1e-4))[:, None]

    # Also ensure any rim_vert right under the chin/throat doesn't poke through front of neck/collar
    for i in np.nonzero(rim_vert)[0]:
        if pv[i, 2] < chin_z + 0.025 and abs(pv[i, 0]) < 0.13 and pv[i, 1] < 0.045:
            pv[i, 1] = 0.048
            pv[i, 2] = max(pv[i, 2], chin_z + 0.03)

    hair["verts"] = pv
    # Remap UV0: kept hair faces -> atlas hair band; tucked inner faces -> dyeable HAIR_SWATCH_UV (never skin!)
    new_uv0 = []
    for fi, f_uv in enumerate(hair["uv0"]):
        if tuck_f[fi]:
            new_uv0.append([HAIR_SWATCH_UV] * len(f_uv))
        else:
            new_uv0.append([(u, HAIR_V0 + (1.0 - HAIR_V0) * v) for (u, v) in f_uv])
    hair["uv0"] = new_uv0
    hair["vcol_r"] = np.where(pure_tuck, 0.0, 1.0).astype(np.float32)

    info = {"scale": [round(sx, 3), round(sy, 3), round(sz, 3)], "deleted": int(tuck_f.sum()),
            "kept": int((~tuck_f).sum()), "repainted": info_repaint, "pushed": int((np.linalg.norm(disp, axis=1) > 1e-4).sum())}
    return hair, hpx, info


# -----------------------------------------------------------------------------
# Part C — join, atlas, rig, export
# -----------------------------------------------------------------------------
def assemble(parts: List[Dict], name: str, part_colors=None) -> bpy.types.Object:
    bm = bmesh.new()
    uv0 = bm.loops.layers.uv.new("UVMap")
    uv2 = bm.loops.layers.uv.new("UVFaceExpr")
    col = bm.loops.layers.color.new("Col")
    for pi, d in enumerate(parts):
        pc = part_colors[pi] if part_colors else (1.0, 1.0, 1.0, 1.0)
        bv = [bm.verts.new(tuple(p)) for p in d["verts"]]
        part_faces = []
        for f, a0, a2 in zip(d["faces"], d["uv0"], d["uv2"]):
            try:
                face = bm.faces.new([bv[i] for i in f])
            except ValueError:
                continue
            face.smooth = True
            part_faces.append(face)
            for lp, t0, t2 in zip(face.loops, a0, a2):
                lp[uv0].uv = t0
                lp[uv2].uv = t2
                lp[col] = pc
        # Guarantee outward-facing normals on EVERY closed shell (zero inside-out Cull-Front black blobs!)
        if part_faces:
            bmesh.ops.recalc_face_normals(bm, faces=part_faces)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    obj = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(obj)
    me.polygons.foreach_set("use_smooth", [True] * len(me.polygons))
    me.uv_layers.active = me.uv_layers["UVMap"]
    if me.color_attributes:
        me.color_attributes.active_color = me.color_attributes[0]
    return obj


def face_samples(data: Dict, px: np.ndarray) -> List[np.ndarray]:
    """4 texel samples per face: centroid + 3 corners pulled 30% toward the centroid."""
    out = []
    for k in range(4):
        us, vs = [], []
        for f in data["uv0"]:
            cu = sum(u for u, _ in f) / len(f); cv = sum(v for _, v in f) / len(f)
            if k == 0:
                us.append(cu); vs.append(cv)
            else:
                u_, v_ = f[(k - 1) % len(f)]
                us.append(cu + 0.7 * (u_ - cu)); vs.append(cv + 0.7 * (v_ - cv))
        out.append(sample_bilinear(px, np.array(us), np.array(vs)))
    return out


def pale_texel_mask(s: np.ndarray) -> np.ndarray:
    """Very light, low-saturation texels (un-masked boundary pixels / white flecks on dyeable hair)."""
    lum = 0.299 * s[..., 0] + 0.587 * s[..., 1] + 0.114 * s[..., 2]
    sat = np.max(s[..., :3], -1) - np.min(s[..., :3], -1)
    return (lum > 0.76) & (sat < 0.24)


def skin_texel_mask(s: np.ndarray) -> np.ndarray:
    """Light, warm, LOW-saturation texels = baked Hunyuan skin (hair is saturated; white/pink accessories excluded)."""
    R, G, B = s[..., 0], s[..., 1], s[..., 2]
    lum = 0.299 * R + 0.587 * G + 0.114 * B
    sat = np.max(s[..., :3], -1) - np.min(s[..., :3], -1)
    return (lum > 0.66) & (sat > 0.10) & (sat < 0.33) & (R >= G) & (G - B > 0.02) & (R - B > 0.10)


def raster_uv_mask(polys, h: int, w: int, dilate: int = 3) -> np.ndarray:
    m = np.zeros((h, w), bool)
    for f in polys:
        p = np.array(f) * np.array([w - 1, h - 1])
        for t in range(1, len(p) - 1):
            a, b, c = p[0], p[t], p[t + 1]
            x0, x1 = int(max(min(a[0], b[0], c[0]) - dilate, 0)), int(min(max(a[0], b[0], c[0]) + dilate, w - 1))
            y0, y1 = int(max(min(a[1], b[1], c[1]) - dilate, 0)), int(min(max(a[1], b[1], c[1]) + dilate, h - 1))
            if x1 < x0 or y1 < y0:
                continue
            gx, gy = np.meshgrid(np.arange(x0, x1 + 1), np.arange(y0, y1 + 1))
            d = (b[1] - c[1]) * (a[0] - c[0]) + (c[0] - b[0]) * (a[1] - c[1])
            if abs(d) < 1e-9:
                continue
            l1 = ((b[1] - c[1]) * (gx - c[0]) + (c[0] - b[0]) * (gy - c[1])) / d
            l2 = ((c[1] - a[1]) * (gx - c[0]) + (a[0] - c[0]) * (gy - c[1])) / d
            l3 = 1 - l1 - l2
            e = dilate / max(np.linalg.norm(b - a) + np.linalg.norm(c - b), 1.0)
            ins = (l1 > -e) & (l2 > -e) & (l3 > -e)
            m[y0:y1 + 1, x0:x1 + 1] |= ins
    return m


def repaint_cheek_skin(hpx: np.ndarray, uvmask: np.ndarray) -> np.ndarray:
    """Inside the UV islands of kept Hunyuan skin faces (outside apricot's face window): paint hair colour."""
    bb = heads_mod.hm_mod.box_blur
    out = hpx.copy()
    if not uvmask.any():
        return out
    hairy = (out[..., 3] > 0.5) & ~skin_texel_mask(out) & ~uvmask
    med = np.median(out[hairy, :3], axis=0) if hairy.any() else np.array([0.85, 0.55, 0.35])
    todo = uvmask & ((out[..., 3] < 0.5) | skin_texel_mask(out) | pale_texel_mask(out))
    good = ((out[..., 3] > 0.5) & ~todo).astype(np.float32)
    for r in (6, 12, 24, 48):
        if not todo.any():
            break
        den = bb(good, radius=r, passes=1)
        fill = np.stack([bb(out[..., k] * good, radius=r, passes=1) / np.maximum(den, 1e-4) for k in range(3)], -1)
        ok = todo & (den > 0.08)
        out[ok, :3] = fill[ok]
        out[ok, 3] = 1.0
        todo &= ~ok
    out[todo, :3] = med
    out[todo, 3] = 1.0
    return out


def clean_hair_texture(hpx: np.ndarray) -> np.ndarray:
    """Inpaint pale skin texels that Hunyuan baked onto hair strands next to the face (pale cheek streaks)."""
    bb = heads_mod.hm_mod.box_blur
    out = hpx.copy()
    for _ in range(3):
        rgb, a = out[..., :3], out[..., 3]
        R, G, B = rgb[..., 0], rgb[..., 1], rgb[..., 2]
        lum = 0.299 * R + 0.587 * G + 0.114 * B
        rb, gb = R - B, G - B
        hairm = (a > 0.5).astype(np.float32)
        frac = bb(hairm, radius=7, passes=1)
        skinlike = (lum > 0.66) & (rb > 0.03) & (rb < 0.19) & (gb > -0.015) & (gb < 0.10)
        tgt = (a < 0.5) & skinlike & (frac > 0.40)
        if not tgt.any():
            break
        den = np.maximum(bb(hairm, radius=7, passes=1), 1e-4)
        fill = np.stack([bb(rgb[..., k] * hairm, radius=7, passes=1) / den for k in range(3)], -1)
        out[tgt, :3] = fill[tgt]
        out[tgt, 3] = 1.0
    return out


def compose_atlas(hpx: np.ndarray, face_tile: np.ndarray, skin_rgb) -> Tuple[np.ndarray, float]:
    hpx = clean_hair_texture(hpx)
    out = np.zeros((1024, 1024, 4), np.float32)
    out[..., :3] = skin_rgb
    # hair band (rows are bottom-up): rows [384, 1024) <- resampled 1024x1024 hair texture
    hb = 1024 - 384
    ys = (np.arange(hb) + 0.5) / hb
    xs = (np.arange(1024) + 0.5) / 1024
    U, Vv = np.meshgrid(xs, ys)
    hair = sample_bilinear(hpx, U, Vv)
    # clean dark muddy crevices / baking blotches inside the hair mask
    rgb, a = hair[..., :3], hair[..., 3]
    lum = 0.299 * rgb[..., 0] + 0.587 * rgb[..., 1] + 0.114 * rgb[..., 2]
    lift = np.clip((0.44 / np.maximum(lum, 1e-3)) ** 0.75, 1.0, 1.9)
    lift = np.where(a > 0.5, lift, 1.0)
    rgb = np.clip(rgb * lift[..., None], 0, 1)
    out[384:, :, :3] = rgb
    out[384:, :, 3] = a
    # face tile (512x384) bottom-left, alpha 0
    th, tw = face_tile.shape[:2]
    u0, v0, u1, v1 = FACE_TILE
    r0, c0 = int(round(v0 * 1024)), int(round(u0 * 1024))
    rows, cols = int(round((v1 - v0) * 1024)), int(round((u1 - u0) * 1024))
    yy = (np.arange(rows) + 0.5) / rows
    xx = (np.arange(cols) + 0.5) / cols
    U2, V2 = np.meshgrid(xx, yy)
    ft = sample_bilinear(np.concatenate([face_tile, np.ones((th, tw, 1), np.float32)], -1), U2, V2)
    out[r0:r0 + rows, c0:c0 + cols, :3] = ft[..., :3]
    out[:384, :, 3] = 0.0
    med = float(np.median(lum[(a > 0.8)])) if (a > 0.8).any() else 0.79
    # "wig cap": every faceplate texel that hair_apricot itself hides under hair (outside its front skin window +
    # ~12mm margin: ears, side cheeks, upper forehead) and the whole cranium swatch become dyeable HAIR (alpha=1).
    # Wherever a Wave-2 wig is narrower/shorter than apricot's, the exposed under-hair surface reads as hair, never
    # as pale skin streaks or poking ears.
    hair_med = np.median(rgb[a > 0.8], axis=0) * 0.93 if (a > 0.8).any() else np.array([0.80, 0.50, 0.32])
    tx = FACE_PROJ_X[0] + ((np.arange(cols) + 0.5) / cols) * (FACE_PROJ_X[1] - FACE_PROJ_X[0])
    tz = FACE_PROJ_Z[0] + ((np.arange(rows) + 0.5) / rows) * (FACE_PROJ_Z[1] - FACE_PROJ_Z[0])
    TX, TZ = np.meshgrid(tx, tz)
    win = in_face_window(TX.ravel(), TZ.ravel()).reshape(rows, cols).astype(np.float32)
    # Keep porcelain forehead skin clean all the way up under even high center-parted bangs (princess_bow Z~1.215!)
    # while ears & outer scalp (|X|>0.245 or Z>1.225) transition cleanly to dyeable hair cap.
    eye_z = heads_mod.REF_CHIN_Z + heads_mod.REF_EYE_CHIN_SPAN
    win[(np.abs(TX) < 0.20) & (TZ >= eye_z + 0.04) & (TZ <= eye_z + 0.195)] = 1.0
    win[(TZ > eye_z + 0.195) | (np.abs(TX) > 0.245)] = 0.0
    bb = heads_mod.hm_mod.box_blur
    win = (bb(win, radius=9, passes=1) > 0.02).astype(np.float32)          # ~12mm skin margin
    cap = np.clip(1.0 - bb(win, radius=2, passes=1) * 1.0, 0, 1)            # soft 3px skin->hair edge
    reg = out[r0:r0 + rows, c0:c0 + cols]
    reg[..., :3] = reg[..., :3] * (1 - cap[..., None]) + hair_med[None, None, :] * cap[..., None]
    reg[..., 3] = cap
    out[r0:r0 + rows, c0:c0 + cols] = reg
    sw_c0 = int(0.5 * 1024)
    sw_mid = int(0.75 * 1024)
    # Left half of bottom-right swatch = clean porcelain skin (A=0) for front forehead behind bangs
    out[:384, sw_c0:sw_mid, :3] = skin_rgb
    out[:384, sw_c0:sw_mid, 3] = 0.0
    # Right half of bottom-right swatch = dyeable hair cap (A=1) for top/back cranium
    out[:384, sw_mid:, :3] = hair_med
    out[:384, sw_mid:, 3] = 1.0
    return out, med


def rig_and_export(obj: bpy.types.Object, long_hair: bool, lm: Dict, out_fbx: Path) -> int:
    hy3d.bake_figurine_vertex_ao(obj, "head")
    arm = hy3d.create_standard_hero_armature(lm)
    obj.vertex_groups.clear()
    vg_h = obj.vertex_groups.new(name="Head")
    vg_1 = obj.vertex_groups.new(name="HairBack.1")
    vg_2 = obj.vertex_groups.new(name="HairBack.2")
    neck_z, sh_z = lm["neck_z"], lm["shoulder_z"]
    for vi, v in enumerate(obj.data.vertices):
        if long_hair and v.co.y > 0.04 and v.co.z < neck_z + 0.05:
            if v.co.z > sh_z - 0.04:
                t = float(np.clip((neck_z + 0.05 - v.co.z) / max((neck_z + 0.05) - (sh_z - 0.04), 0.08), 0, 1))
                vg_h.add([vi], 1 - t, "REPLACE")
                vg_1.add([vi], t, "REPLACE")
            else:
                t = float(np.clip(((sh_z - 0.04) - v.co.z) / 0.24, 0, 1))
                vg_1.add([vi], 1 - t, "REPLACE")
                vg_2.add([vi], t, "REPLACE")
        else:
            vg_h.add([vi], 1.0, "REPLACE")
    mod = obj.modifiers.new("Armature", "ARMATURE")
    mod.object = arm
    obj.parent = arm
    return hy3d.export_rigged_fbx(arm, [obj], out_fbx)


def ensure_sources() -> None:
    SRC_DIR.mkdir(parents=True, exist_ok=True)
    for hid, _, _ in HEADS:
        for suffix in (".fbx", "_albedo.png"):
            dst = SRC_DIR / f"{hid}{suffix}"
            if not dst.is_file():
                shutil.copy2(ART_HEADS / hid / f"{hid}{suffix}", dst)


def count_front_backfaces(obj: bpy.types.Object) -> int:
    me = obj.data
    mw = obj.matrix_world
    verts = [tuple(mw @ v.co) for v in me.vertices]
    faces = [[me.loops[l].vertex_index for l in p.loop_indices] for p in me.polygons]
    normals = np.array([tuple((mw.to_3x3() @ p.normal).normalized()) for p in me.polygons])
    bvh = BVHTree.FromPolygons(verts, faces)
    # Check both level (0 deg) and live Unity studio pitch (+4.5 deg) front camera rays
    hits = 0
    for pitch_deg in (0.0, 4.5):
        pr = math.radians(pitch_deg)
        rdir = V((0.0, math.cos(pr), -math.sin(pr))).normalized()
        for z in np.linspace(0.76, 1.36, 61):
            for x in np.linspace(-0.36, 0.36, 73):
                origin = V((x, 0.0, z)) - rdir * 2.0
                loc, _, idx, _ = bvh.ray_cast(origin, rdir)
                if idx is not None and float(np.dot(normals[idx], rdir)) > 0.05:
                    hits += 1
    return hits


def process_all() -> List[dict]:
    # A full rebuild must not overwrite the hand-lofted locks with old shells.
    import build_combed_hair as combed
    import build_crown_hair as crown

    lm = json.loads(LANDMARKS_FILE.read_text(encoding="utf-8"))
    ensure_sources()
    base_head, face_bake, ry_front, apx, skin_rgb = build_faceplate()
    face_tile = bake_face_tile(face_bake, apx, skin_rgb)
    # reference scalp metrics measured on hair_apricot itself
    aobj = import_mesh(RES / "Models" / "hair_apricot.fbx")
    adata = mesh_to_data(aobj, keep_uv2=True)
    afc = face_colors(adata, apx)
    avc = np.zeros((len(adata["verts"]), 4)); ac = np.zeros(len(adata["verts"]))
    for fi, f in enumerate(adata["faces"]):
        for vi in f:
            avc[vi] += afc[fi]; ac[vi] += 1
    avc /= np.maximum(ac, 1)[:, None]
    eye_z = heads_mod.REF_CHIN_Z + heads_mod.REF_EYE_CHIN_SPAN
    ref = scalp_metrics(adata["verts"], avc, eye_z)
    print(f"📐 apricot scalp ref {ref}")

    report = []
    for hid, long_hair, acc in HEADS:
        if hid in combed.COMBED or hid in crown.STYLES:
            continue
        hair, hpx, info = build_hair_shell(hid, acc, ref, base_head, ry_front)
        bpy.ops.wm.read_factory_settings(use_empty=True)
        obj = assemble([base_head, hair], f"Hair_{hid}")
        obj.data.calc_loop_triangles()
        tris = len(obj.data.loop_triangles)
        bf_hits = count_front_backfaces(obj)
        atlas, med = compose_atlas(repaint_cheek_skin(hpx, hair.pop("_cheek_uvmask")), face_tile, skin_rgb)
        out_dir = ART_HEADS / hid
        write_px(atlas, out_dir / f"{hid}_albedo.png")
        shutil.copy2(RES / "Textures" / "expr_hair_apricot.png", out_dir / f"{hid}_expr.png")
        heads_mod.render_studio_icon(obj, out_dir / f"{hid}_albedo.png", out_dir / f"{hid}_icon.png", size=256, yaw_deg=-12.0, pitch_deg=10.0)
        kb = rig_and_export(obj, long_hair, lm, out_dir / f"{hid}.fbx")
        info.update({"id": hid, "tris": tris, "fbx_kb": kb, "base_luma_srgb": round(med, 3), "front_backfaces": bf_hits})
        report.append(info)
        print(f"✅ [{hid}] tris={tris} fbx={kb}KB scale={info['scale']} tucked={info['deleted']} pushed={info['pushed']} backfaces={bf_hits} luma={med:.3f}")
    report.extend(combed.main(ART_HEADS))
    report.extend(combed.main(ART_HEADS, crown.STYLES, crown.Crown))
    (OUT_HY3D / "p1_heads_graft_manifest.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
    return report


# -----------------------------------------------------------------------------
# QA
# -----------------------------------------------------------------------------
def doll_head_tiles(head_fbx: Path, head_tex: Path, base_luma: float, dyes, yaws, size: int = 320) -> List[np.ndarray]:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(RES / "Models" / "hero_chibi_rig.fbx"))
    for o in list(bpy.context.scene.objects):
        if o.type == "MESH":
            if "TorsoInner" in o.name or "UpperArms" in o.name:
                bpy.data.objects.remove(o, do_unlink=True)
            else:
                heads_mod.bind_simple_clay_mat(o, RES / "Textures" / "body_skin.png")
    before = set(bpy.context.scene.objects)
    bpy.ops.import_scene.fbx(filepath=str(RES / "Models" / "tpl_peterpan_puff.fbx"))
    for o in bpy.context.scene.objects:
        if o not in before and o.type == "MESH":
            heads_mod.bind_simple_clay_mat(o, RES / "Textures" / "tpl_pink_gingham.png")
    before = set(bpy.context.scene.objects)
    bpy.ops.import_scene.fbx(filepath=str(head_fbx))
    head = [o for o in bpy.context.scene.objects if o not in before and o.type == "MESH"][0]
    img = bpy.data.images.load(str(head_tex))
    img.alpha_mode = "CHANNEL_PACKED"
    # base luma in the same space make_recolor_head_mat measures in
    w_, h_ = img.size
    _px = np.empty(w_ * h_ * 4, np.float32)
    img.pixels.foreach_get(_px)
    _px = _px.reshape(h_, w_, 4)
    _s = heads_mod.lin_to_srgb(_px[..., :3])
    _l = 0.299 * _s[..., 0] + 0.587 * _s[..., 1] + 0.114 * _s[..., 2]
    base_luma = float(np.median(_l[_px[..., 3] > 0.8])) if (_px[..., 3] > 0.8).any() else base_luma
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_EEVEE"
    sc.render.resolution_x = size
    sc.render.resolution_y = size
    sc.render.film_transparent = True
    sc.view_settings.view_transform = "Standard"
    w = bpy.data.worlds.new("W"); w.use_nodes = True
    w.node_tree.nodes["Background"].inputs[0].default_value = (1.0, 0.96, 0.98, 1.0)
    w.node_tree.nodes["Background"].inputs[1].default_value = 1.15
    sc.world = w
    sd = bpy.data.lights.new("S", "SUN"); sd.energy = 2.4
    s = bpy.data.objects.new("S", sd); sc.collection.objects.link(s)
    s.rotation_euler = (math.radians(36), math.radians(-22), math.radians(-26))
    cd = bpy.data.cameras.new("C"); cd.type = "ORTHO"; cd.ortho_scale = 1.16
    cam = bpy.data.objects.new("C", cd); sc.collection.objects.link(cam); sc.camera = cam
    tiles = []
    for dye in dyes:
        for yaw in yaws:
            mat = heads_mod.make_recolor_head_mat(img, base_luma, dye[0] if dye else None, dye[1] if dye else None)
            head.data.materials.clear(); head.data.materials.append(mat)
            tgt = V((0.0, 0.0, 1.10))
            yr, pr = math.radians(yaw), math.radians(6.0)
            cam.location = (3.8 * math.cos(pr) * math.sin(yr), -3.8 * math.cos(pr) * math.cos(yr), tgt.z + 3.8 * math.sin(pr))
            cam.rotation_euler = (tgt - cam.location).to_track_quat("-Z", "Y").to_euler()
            tmp = OUT_HY3D / "_graft_qa.png"
            sc.render.filepath = str(tmp)
            bpy.ops.render.render(write_still=True)
            im = bpy.data.images.load(str(tmp))
            px = np.empty(size * size * 4, np.float32); im.pixels.foreach_get(px)
            bpy.data.images.remove(im); tmp.unlink(missing_ok=True)
            rgba = np.flipud(px.reshape(size, size, 4))
            bg = np.array([0.80, 0.70, 0.95], np.float32)
            a = rgba[..., 3:4]
            tiles.append(np.concatenate([bg * (1 - a) + rgba[..., :3] * a, np.ones((size, size, 1), np.float32)], -1))
    return tiles


def grid(tiles: List[np.ndarray], cols: int, out: Path) -> None:
    h, w = tiles[0].shape[:2]
    rows = math.ceil(len(tiles) / cols)
    g = np.ones((rows * h, cols * w, 4), np.float32)
    for i, t in enumerate(tiles):
        r, c = divmod(i, cols)
        g[r * h:(r + 1) * h, c * w:(c + 1) * w] = t
    hy3d.save_rgba_png(g, out)
    print(f"🖼️ {out}")


def render_qa() -> None:
    milktea = ((0.80, 0.635, 0.494), (0.62, 0.455, 0.329))
    sakura = ((0.957, 0.612, 0.722), (0.816, 0.416, 0.557))
    front, threesixty = [], []
    front += doll_head_tiles(RES / "Models" / "hair_apricot.fbx", RES / "Textures" / "hair_apricot.png", 0.82, [None, milktea, sakura], [0.0])
    front += doll_head_tiles(RES / "Models" / "hair_milktea_long.fbx", RES / "Textures" / "hair_milktea_long.png", 0.70, [None, milktea, sakura], [0.0])
    man = {d["id"]: d for d in json.loads((OUT_HY3D / "p1_heads_graft_manifest.json").read_text())}
    for hid, _, _ in HEADS:
        luma = man.get(hid, {}).get("base_luma_srgb", 0.79)
        fbx, tex = ART_HEADS / hid / f"{hid}.fbx", ART_HEADS / hid / f"{hid}_albedo.png"
        front += doll_head_tiles(fbx, tex, luma, [None, milktea, sakura], [0.0])
        threesixty += doll_head_tiles(fbx, tex, luma, [milktea], [-38.0, 90.0, 180.0])
    TMP.mkdir(exist_ok=True)
    grid(front, 6, TMP / "qa_p1_heads_faceplate_graft.png")
    grid(threesixty, 6, TMP / "qa_p1_heads_graft_360.png")


def debug_parts(hid: str) -> None:
    """Flat-colour render of the 2 watertight closed shells (base_head red / wig blue) for seam diagnosis."""
    ensure_sources()
    base_head, _, ry_front, apx, skin_rgb = build_faceplate()
    aobj = import_mesh(RES / "Models" / "hair_apricot.fbx")
    adata = mesh_to_data(aobj, keep_uv2=True)
    afc = face_colors(adata, apx)
    avc = np.zeros((len(adata["verts"]), 4)); ac = np.zeros(len(adata["verts"]))
    for fi, f in enumerate(adata["faces"]):
        for vi in f:
            avc[vi] += afc[fi]; ac[vi] += 1
    avc /= np.maximum(ac, 1)[:, None]
    ref = scalp_metrics(adata["verts"], avc, heads_mod.REF_CHIN_Z + heads_mod.REF_EYE_CHIN_SPAN)
    acc = dict((h[0], h[2]) for h in HEADS)[hid]
    hair, _, _ = build_hair_shell(hid, acc, ref, base_head, ry_front)
    hair.pop("_cheek_uvmask", None)
    bpy.ops.wm.read_factory_settings(use_empty=True)
    obj = assemble([base_head, hair], "Dbg", [(1, 0.3, 0.3, 1), (0.3, 0.5, 1, 1)])
    mat = bpy.data.materials.new("D"); mat.use_nodes = True
    nt = mat.node_tree; nt.nodes.clear()
    o = nt.nodes.new("ShaderNodeOutputMaterial"); b = nt.nodes.new("ShaderNodeBsdfDiffuse")
    at = nt.nodes.new("ShaderNodeAttribute"); at.attribute_name = "Col"
    nt.links.new(at.outputs["Color"], b.inputs["Color"]); nt.links.new(b.outputs["BSDF"], o.inputs["Surface"])
    obj.data.materials.append(mat)
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_EEVEE"; sc.render.resolution_x = 512; sc.render.resolution_y = 512
    sc.render.film_transparent = True
    sd = bpy.data.lights.new("S", "SUN"); sd.energy = 3.0
    s = bpy.data.objects.new("S", sd); sc.collection.objects.link(s); s.rotation_euler = (0.6, -0.3, -0.4)
    cd = bpy.data.cameras.new("C"); cd.type = "ORTHO"; cd.ortho_scale = 0.95
    cam = bpy.data.objects.new("C", cd); sc.collection.objects.link(cam); sc.camera = cam
    tiles = []
    for yaw in (0.0, -40.0, -90.0):
        tgt = V((0, 0, 1.08)); yr = math.radians(yaw)
        cam.location = (3.5 * math.sin(yr), -3.5 * math.cos(yr), 1.15)
        cam.rotation_euler = (tgt - cam.location).to_track_quat("-Z", "Y").to_euler()
        tmp = OUT_HY3D / "_dbg.png"; sc.render.filepath = str(tmp); bpy.ops.render.render(write_still=True)
        im = bpy.data.images.load(str(tmp)); px = np.empty(512 * 512 * 4, np.float32); im.pixels.foreach_get(px)
        bpy.data.images.remove(im); tmp.unlink(missing_ok=True)
        rgba = np.flipud(px.reshape(512, 512, 4)); a = rgba[..., 3:4]
        tiles.append(np.concatenate([0.15 * (1 - a) + rgba[..., :3] * a, np.ones((512, 512, 1), np.float32)], -1))
    grid(tiles, 3, TMP / f"dbg_parts_{hid}.png")


def main() -> int:
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    ap = argparse.ArgumentParser()
    ap.add_argument("--all", action="store_true")
    ap.add_argument("--qa-only", action="store_true")
    ap.add_argument("--debug", default="")
    a = ap.parse_args(argv)
    if a.debug:
        debug_parts(a.debug)
        return 0
    if not a.qa_only:
        process_all()
    render_qa()
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
