#!/usr/bin/env python3
"""Rebuild the 6 Wave-2 dress silhouettes to the `tpl_sailor_puff` gold standard, then re-render
all Wave-2 Board25D sprites and studio icons with the exact runtime 3-zone tint maths.

Contract (agreed with @scene-3d-dev, board #119 / #121):
  * Same 6-slot UV atlas as tpl_*  -> any tpl_base_<pattern>.png maps 1:1.
  * vcol.rgb one-hot zones: R = fabric (_Color), G = white trim (_TrimColor), B = bow/sash (_AccentColor).
  * vcol.a  = baked figurine AO.
  * Fixed-colour details (gold clasps/buttons, pearls, embroidery) live on the G zone and sample the flat
    swatch strip v in [0.446, 0.474] (painted by gen_wave2_textures.py into every dress texture).
  * Runtime colours: PaperDoll3DStage.ComputeZoneTints(ItemDef.accent); pattern = WardrobeStyleCatalog.PatternKeyOf(id)
    (non-solid -> tpl_base_<pattern>, solid -> <id>_albedo, cheongsam always its own albedo).

Usage (Blender 5.2.1):
  Blender --background --python Tools/ai3d/build_wave2_dresses.py -- --build
  Blender --background --python Tools/ai3d/build_wave2_dresses.py -- --board
  Blender --background --python Tools/ai3d/build_wave2_dresses.py -- --starter-icons
  Blender --background --python Tools/ai3d/build_wave2_dresses.py -- --qa
  (or --all)
"""
from __future__ import annotations

import argparse
import json
import math
import re
import sys
from pathlib import Path
from typing import Callable, Dict, List, Optional, Tuple

import bmesh
import bpy
import mathutils
import numpy as np

ROOT = Path(__file__).resolve().parents[2]
TOOLS = ROOT / "Tools" / "ai3d"
OUT_HY3D = TOOLS / "out_hy3d"
RES = ROOT / "Assets" / "DressSort" / "Resources" / "Dress3D"
TEX_DIR = RES / "Textures"
MODELS_DIR = RES / "Models"
ART = ROOT / "Assets" / "DressSort" / "ArtCdn"
ITEMS_DIR = ROOT / "Assets" / "DressSort" / "Data" / "Items"
WAVE2_MANIFEST = ROOT / "Assets" / "DressSort" / "Data" / "wave2_catalog_manifest.json"
TMP = ROOT / "tmp"
LANDMARKS_FILE = OUT_HY3D / "hero_landmarks.json"

sys.path.insert(0, str(TOOLS))
import build_route2_dresses as r2  # noqa: E402
import process_hy3d_assets as hy3d  # noqa: E402

V = mathutils.Vector
VF, VT, VB = r2.VCOL_FABRIC, r2.VCOL_TRIM, r2.VCOL_BOW
TORSO_CY = r2.TORSO_CY

# Must match gen_wave2_textures.py
SWATCH_ORDER = ["gold", "gold_deep", "pearl", "blossom", "blossom_deep", "blossom_core", "leaf", "cream", "rose", "ink"]
SWATCH_U0, SWATCH_DU, SWATCH_V = 0.02, 0.05, 0.460

WAVE2_IDS = [
    "dress_lolita_bell", "dress_pinafore_jumper", "dress_tennis_pleat",
    "dress_princess_gown", "dress_winter_cape", "dress_cheongsam_silk",
]


def sw(name: str, half: float = 0.004) -> Tuple[float, float, float, float]:
    u = SWATCH_U0 + SWATCH_DU * (SWATCH_ORDER.index(name) + 0.5)
    return (u - half, SWATCH_V - half, u + half, SWATCH_V + half)


# =============================================================================
# Geometry helpers
# =============================================================================
def add_ellipsoid_frame(bm, center, X, Y, Z, radii, uv_rect, vcol, u_seg=8, v_seg=4) -> None:
    """Closed quad ellipsoid with an arbitrary local frame (X, Y, Z unit vectors)."""
    uv_layer, col_layer = r2._ensure_uv_and_col(bm)
    u0, v0, u1, v1 = uv_rect
    c = V(center)
    bottom = bm.verts.new(c - Z * radii[2])
    top = bm.verts.new(c + Z * radii[2])
    rings = []
    for iv in range(1, v_seg):
        phi = -0.5 * math.pi + math.pi * iv / float(v_seg)
        cp, sp = math.cos(phi), math.sin(phi)
        ring = []
        for iu in range(u_seg):
            th = 2.0 * math.pi * iu / u_seg
            p = c + X * (cp * math.cos(th) * radii[0]) + Y * (cp * math.sin(th) * radii[1]) + Z * (sp * radii[2])
            ring.append(bm.verts.new(p))
        rings.append(ring)

    def face(vs):
        try:
            f = bm.faces.new(vs)
        except ValueError:
            return
        f.smooth = True
        for i, lp in enumerate(f.loops):
            lp[uv_layer].uv = (u0 + (u1 - u0) * (0.25 + 0.5 * (i % 2)), v0 + (v1 - v0) * (0.25 + 0.5 * (i // 2 % 2)))
            lp[col_layer] = vcol

    for iu in range(u_seg):
        ju = (iu + 1) % u_seg
        face([bottom, rings[0][ju], rings[0][iu]])
        face([top, rings[-1][iu], rings[-1][ju]])
    for iv in range(len(rings) - 1):
        for iu in range(u_seg):
            ju = (iu + 1) % u_seg
            face([rings[iv][iu], rings[iv][ju], rings[iv + 1][ju], rings[iv + 1][iu]])


def add_closed_tube_loop(bm, centers: List[V], radius_fn: Callable[[int], float], uv_rect, vcol, nseg: int = 10,
                         axis_center: Tuple[float, float] = (0.0, TORSO_CY)) -> None:
    """Closed torus-like tube following a closed centre loop (fur trims, pearl-free collars)."""
    uv_layer, col_layer = r2._ensure_uv_and_col(bm)
    u0, v0, u1, v1 = uv_rect
    n = len(centers)
    rings = []
    for i, c in enumerate(centers):
        t = (centers[(i + 1) % n] - centers[i - 1]).normalized()
        radial = V((c.x - axis_center[0], c.y - axis_center[1], 0.0))
        radial = radial.normalized() if radial.length > 1e-6 else V((1, 0, 0))
        N = (radial - t * radial.dot(t)).normalized()
        B = t.cross(N).normalized()
        r = radius_fn(i)
        ring = []
        for k in range(nseg):
            a = 2.0 * math.pi * k / nseg
            ring.append(bm.verts.new(c + N * (math.cos(a) * r) + B * (math.sin(a) * r)))
        rings.append(ring)
    faces = []
    for i in range(n):
        j = (i + 1) % n
        for k in range(nseg):
            l = (k + 1) % nseg
            try:
                f = bm.faces.new([rings[i][k], rings[i][l], rings[j][l], rings[j][k]])
            except ValueError:
                continue
            f.smooth = True
            for lp, uv in zip(f.loops, [(u0, v0), (u1, v0), (u1, v1), (u0, v1)]):
                lp[uv_layer].uv = uv
                lp[col_layer] = vcol
            faces.append(f)
    bmesh.ops.recalc_face_normals(bm, faces=faces)


def ellipse_loop(rx: float, ry: float, z: float, n: int, cy: float = TORSO_CY, wave_amp: float = 0.0, waves: int = 0) -> List[V]:
    pts = []
    for i in range(n):
        th = -math.pi + 2.0 * math.pi * i / n
        m = 1.0 + wave_amp * math.cos(waves * th)
        pts.append(V((rx * m * math.sin(th), cy - ry * m * math.cos(th), z)))
    return pts


def skirt_pt(P: Dict, t: float, theta: float, scale: float = 1.0, dz: float = 0.0) -> V:
    """Exact replica of build_route2_dresses.build_pleated_skirt_mesh.sample_ring."""
    t = max(0.0, min(1.0, t))
    bell = math.pow(t, P["bell_power"])
    bulge = 1.0 + P.get("bell_bulge", 0.0) * math.sin(math.pi * t)
    rx = (P["rx_top"] + (P["rx_bot"] - P["rx_top"]) * bell) * bulge
    ry = (P["ry_top"] + (P["ry_bot"] - P["ry_top"]) * bell) * bulge
    z_base = P["z_top"] - (P["z_top"] - P["z_bot"]) * t
    amp = P["pleat_amp"] * math.pow(t, 1.15)
    sc = P.get("scallop_amp", 0.008) * math.pow(t, 1.5)
    cy = TORSO_CY + 0.006 * t
    wave = math.cos(P["pleats"] * theta)
    r_mod = (1.0 + amp * wave) * scale
    return V((rx * r_mod * math.sin(theta), cy - ry * r_mod * math.cos(theta), z_base - sc * wave + dz))


def build_skirt(bm, P: Dict, uv_rect, vcol, ns: int, n_steps: int, cap_bottom: bool = False) -> None:
    r2.build_pleated_skirt_mesh(
        bm, z_top=P["z_top"], z_bot=P["z_bot"], rx_top=P["rx_top"], ry_top=P["ry_top"],
        rx_bot=P["rx_bot"], ry_bot=P["ry_bot"], pleats=P["pleats"], pleat_amp=P["pleat_amp"],
        uv_rect=uv_rect, vcol=vcol, bell_power=P["bell_power"], scallop_amp=P.get("scallop_amp", 0.008),
        ns=ns, n_steps=n_steps, cap_bottom=cap_bottom, bell_bulge=P.get("bell_bulge", 0.0),
    )


def build_skirt_band(bm, P: Dict, rows: List[Tuple[float, float, float]], uv_rect, vcol, ns: int) -> None:
    """Band hugging the skirt surface. rows = [(t, scale, dz), ...] top -> bottom (edges embedded at scale ~1)."""
    rings = []
    for t, s, dz in rows:
        rings.append([tuple(skirt_pt(P, t, -math.pi + 2.0 * math.pi * i / ns, s, dz)) for i in range(ns)])
    rings.reverse()  # bottom -> top keeps the same outward winding as build_pleated_skirt_mesh
    r2._add_revolved_tube(bm, rings, uv_rect, vcol, closed_u=True)


def skirt_frame(P: Dict, t: float, theta: float, out: float = 0.006):
    p = skirt_pt(P, t, theta)
    Td = skirt_pt(P, min(1.0, t + 0.01), theta) - skirt_pt(P, max(0.0, t - 0.01), theta)
    Ta = skirt_pt(P, t, theta + 0.01) - skirt_pt(P, t, theta - 0.01)
    n = Ta.cross(Td).normalized()
    radial = V((math.sin(theta), -math.cos(theta), 0.0))
    if n.dot(radial) < 0:
        n = -n
    up = (-Td).normalized()
    up = (up - n * up.dot(n)).normalized()
    right = up.cross(n).normalized()
    return p + n * out, right, up, n


BODICE_PROFILE = [  # (z, rx, ry, cy) from build_bodice_mesh (sleeved)
    (0.528, 0.158, 0.128, -0.045), (0.600, 0.154, 0.124, -0.044), (0.678, 0.146, 0.118, -0.043),
    (0.742, 0.132, 0.104, -0.042), (0.778, 0.096, 0.080, -0.041), (0.808, 0.066, 0.062, -0.040),
]


def bodice_frame(z: float, theta: float, out: float = 0.004):
    prof = BODICE_PROFILE
    z = max(prof[0][0], min(prof[-1][0], z))
    for i in range(len(prof) - 1):
        if prof[i][0] <= z <= prof[i + 1][0]:
            a, b = prof[i], prof[i + 1]
            f = (z - a[0]) / max(b[0] - a[0], 1e-6)
            rx, ry, cy = (a[1] + (b[1] - a[1]) * f, a[2] + (b[2] - a[2]) * f, a[3] + (b[3] - a[3]) * f)
            break
    p = V((rx * math.sin(theta), cy - ry * math.cos(theta), z))
    n = V((math.sin(theta) / rx, -math.cos(theta) / ry, 0.25)).normalized()
    up = V((0, 0, 1))
    up = (up - n * up.dot(n)).normalized()
    right = up.cross(n).normalized()
    return p + n * out, right, up, n


def add_blossom(bm, center: V, right: V, up: V, n: V, r: float, petal: str = "blossom", leaves: bool = True) -> None:
    for k in range(5):
        a = math.radians(90 + k * 72)
        d = right * math.cos(a) + up * math.sin(a)
        side = n.cross(d).normalized()
        add_ellipsoid_frame(bm, center + d * (r * 0.62), d, side, n, (r * 0.62, r * 0.46, r * 0.20), sw(petal), VT, 8, 4)
    add_ellipsoid_frame(bm, center + n * (r * 0.10), right, up, n, (r * 0.30, r * 0.30, r * 0.24), sw("blossom_core"), VT, 8, 4)
    if leaves:
        for a_deg in (215, 325):
            a = math.radians(a_deg)
            d = right * math.cos(a) + up * math.sin(a)
            side = n.cross(d).normalized()
            add_ellipsoid_frame(bm, center + d * (r * 1.30) - n * (r * 0.05), d, side, n, (r * 0.62, r * 0.26, r * 0.14), sw("leaf"), VT, 8, 3)


def add_bow_custom(bm, center, scale: float, uv_rect, vcol) -> None:
    """build_route2_dresses.build_3d_bow with configurable UV/zone (gold bows on the G swatch)."""
    cx, cy, cz = center
    r2._add_ellipsoid_part(bm, (cx, cy, cz), (0.022 * scale, 0.016 * scale, 0.020 * scale), (0, 0, 0), uv_rect, vcol, u_seg=8, v_seg=4)
    for s in (-1.0, 1.0):
        r2._add_ellipsoid_part(bm, (cx + s * 0.048 * scale, cy - 0.005 * scale, cz + 0.006 * scale),
                               (0.048 * scale, 0.018 * scale, 0.032 * scale), (0.0, s * 0.16, s * 0.22),
                               uv_rect, vcol, u_seg=8, v_seg=5, pinch_x=s * 0.55)
        r2._add_ellipsoid_part(bm, (cx + s * 0.026 * scale, cy - 0.002 * scale, cz - 0.046 * scale),
                               (0.016 * scale, 0.009 * scale, 0.048 * scale), (-0.12, -s * 0.28, 0.0),
                               uv_rect, vcol, u_seg=6, v_seg=4)


def front_patch(bm, z0: float, z1: float, half_ang: float, uv_rect, vcol, lift: float = 0.004, n_u: int = 8, n_v: int = 4) -> None:
    """Thin open panel hugging the bodice front (same parameterisation as the pinafore bib)."""
    rings = []
    for iv in range(n_v + 1):
        tv = iv / float(n_v)
        z = z0 + tv * (z1 - z0)
        rx = 0.163 - 0.012 * tv
        ry = 0.136 - 0.008 * tv
        ring = []
        for iu in range(n_u + 1):
            th = -half_ang + 2.0 * half_ang * iu / float(n_u)
            ring.append((rx * math.sin(th), TORSO_CY - ry * math.cos(th) - lift, z))
        rings.append(ring)
    r2._add_revolved_tube(bm, rings, uv_rect, vcol, closed_u=False)


def sailor_collar_stripe(bm, f0: float, f1: float, ns: int = 24) -> None:
    """Fabric-coloured (R) stripe inlaid along the sailor collar's outer edge; edges embedded flush."""
    rows = {f: [] for f in (f0, 0.5 * (f0 + f1), f1)}
    for i in range(ns):
        theta = -math.pi + (2.0 * math.pi * i) / ns
        s, c, abs_t = math.sin(theta), math.cos(theta), abs(theta)
        front_v_out = max(0.0, 1.0 - abs_t / 1.44) ** 1.12
        sh_slope = math.sin(abs_t) ** 1.20
        back_sq = 1.0 / (1.0 + math.exp(-(abs_t - 1.95) * 6.5))
        front_v_in = max(0.0, 1.0 - abs_t / 0.58) ** 1.30
        r_in_x, r_in_y = 0.065 + 0.006 * front_v_in, 0.063 + 0.052 * front_v_in
        z_in = 0.812 - 0.086 * front_v_in
        rx_out = 0.152 + 0.014 * back_sq
        ry_out = 0.126 + 0.012 * front_v_out + 0.014 * back_sq
        z_out = 0.786 - 0.014 * sh_slope - 0.094 * front_v_out - 0.130 * back_sq
        x0, y0 = r_in_x * s, -0.040 - r_in_y * c
        x1, y1 = rx_out * s, TORSO_CY - ry_out * c
        xm, ym, zm = (x0 + x1) * 0.5, (y0 + y1) * 0.5, (z_in + z_out) * 0.5 + 0.005
        o = V((x1 * 1.003, y1 * 1.003, z_out + 0.0024))
        m = V((xm, ym, zm + 0.003))
        for f in rows:
            lift = 0.0016 if f == 0.5 * (f0 + f1) else 0.0004
            p = o.lerp(m, f)
            rows[f].append((p.x, p.y, p.z + lift))
    ordered = [rows[k] for k in sorted(rows.keys(), reverse=True)]
    r2._add_revolved_tube(bm, ordered, r2.UV_SLEEVE, VF, closed_u=True)


def stand_collar(bm, uv_rect, vcol, ns: int = 24) -> None:
    prof = [(0.784, 0.076, 0.072), (0.812, 0.072, 0.068), (0.834, 0.068, 0.064), (0.840, 0.062, 0.058), (0.830, 0.057, 0.053)]
    rings = []
    for z, rx, ry in prof:
        rings.append([(rx * math.sin(-math.pi + 2 * math.pi * i / ns), -0.040 - ry * math.cos(-math.pi + 2 * math.pi * i / ns), z) for i in range(ns)])
    r2._add_revolved_tube(bm, rings, uv_rect, vcol, closed_u=True)


def cape_shell(bm, ns: int = 32) -> None:
    prof = [  # (z, rx, ry) hem inner-return -> neck: rounded dome over the shoulders, then a soft vertical drop
        (0.692, 0.244, 0.206), (0.676, 0.268, 0.228), (0.700, 0.264, 0.224), (0.730, 0.250, 0.212),
        (0.760, 0.216, 0.184), (0.784, 0.166, 0.142), (0.800, 0.112, 0.098), (0.810, 0.076, 0.070),
    ]
    rings = []
    for z, rx, ry in prof:
        ring = []
        for i in range(ns):
            th = -math.pi + 2.0 * math.pi * i / ns
            m = 1.0 + 0.014 * math.cos(6 * th) * (1.0 if z < 0.70 else 0.0)
            ring.append((rx * m * math.sin(th), -0.040 - ry * m * math.cos(th), z))
        rings.append(ring)
    r2._add_revolved_tube(bm, rings, r2.UV_BODICE, VF, closed_u=True, ring_vs=[0.0, 0.0, 0.18, 0.36, 0.56, 0.74, 0.90, 1.0])


def pinafore_bib_straps(bm, det) -> None:
    """build_route2_dresses.build_pinafore_bib_and_straps, with gold buttons on the fixed swatch (G)."""
    rings = []
    for iv in range(5):
        tv = iv / 4.0
        z = 0.538 + tv * (0.696 - 0.538)
        rx, ry, half = 0.163 - 0.012 * tv, 0.136 - 0.008 * tv, 0.68 - 0.10 * tv
        rings.append([(rx * math.sin(-half + 2 * half * iu / 8.0), TORSO_CY - ry * math.cos(-half + 2 * half * iu / 8.0) - 0.004, z) for iu in range(9)])
    r2._add_revolved_tube(bm, rings, r2.UV_BODICE, VF, closed_u=False)
    for side in (-1.0, 1.0):
        path = [V((side * 0.072, -0.172, 0.682)), V((side * 0.088, -0.146, 0.746)), V((side * 0.098, -0.080, 0.792)),
                V((side * 0.096, -0.012, 0.790)), V((side * 0.088, 0.056, 0.744)), V((side * 0.078, 0.084, 0.642)),
                V((side * 0.074, 0.090, 0.542))]
        pts = []
        for k in range(13):
            u = k / 12.0 * (len(path) - 1)
            i0 = min(int(u), len(path) - 2)
            pts.append(path[i0].lerp(path[i0 + 1], u - i0))
        srings = []
        for k, p in enumerate(pts):
            tan = (pts[min(k + 1, len(pts) - 1)] - pts[max(k - 1, 0)]).normalized()
            out_n = V((p.x * 0.45, p.y - TORSO_CY, (p.z - 0.66) * 0.9)).normalized()
            side_v = tan.cross(out_n).normalized()
            out_n = side_v.cross(tan).normalized()
            w, t = 0.022, 0.007
            srings.append([tuple(p - side_v * w - out_n * t), tuple(p + side_v * w - out_n * t),
                           tuple(p + side_v * w + out_n * t), tuple(p - side_v * w + out_n * t)])
        r2._add_revolved_tube(bm, srings, r2.UV_BODICE, VF, closed_u=True, flip_normal=True)
        n = V((side * 0.30, -1.0, 0.10)).normalized()
        add_ellipsoid_frame(det, V((side * 0.072, -0.183, 0.680)), V((1, 0, 0)), V((0, 0, 1)), n, (0.016, 0.016, 0.008), sw("gold"), VT, 10, 5)


# =============================================================================
# The six silhouettes  -> returns (bow_z, pleats, ao_template_name)
# =============================================================================
def geo_lolita_bell(bm, det):
    r2.build_bodice_mesh(bm, sleeveless=False, v_neck=False, ns=20)
    r2.build_puff_sleeve(bm, +1, puffy=1.06, ns=20)
    r2.build_puff_sleeve(bm, -1, puffy=1.06, ns=20)
    P1 = dict(z_top=0.532, z_bot=0.330, rx_top=0.178, ry_top=0.146, rx_bot=0.352, ry_bot=0.294, pleats=14,
              pleat_amp=0.050, bell_power=0.60, scallop_amp=0.012, bell_bulge=0.10)
    P2 = dict(z_top=0.372, z_bot=0.232, rx_top=0.302, ry_top=0.252, rx_bot=0.394, ry_bot=0.330, pleats=18,
              pleat_amp=0.046, bell_power=0.80, scallop_amp=0.012)
    P3 = dict(z_top=0.262, z_bot=0.198, rx_top=0.352, ry_top=0.294, rx_bot=0.398, ry_bot=0.332, pleats=22,
              pleat_amp=0.040, bell_power=0.90, scallop_amp=0.010)
    build_skirt(bm, P1, r2.UV_SKIRT, VF, ns=28, n_steps=4)
    build_skirt(bm, P2, r2.UV_SKIRT, VF, ns=28, n_steps=3)
    build_skirt(bm, P3, r2.UV_PETTICOAT, VT, ns=28, n_steps=2)
    r2.build_waist_sash(bm, z_mid=0.544, half_h=0.020, rx=0.174, ry=0.142, ns=16, detailed=False)
    r2.build_collar(bm, style="lolita", sleeveless=False, ns=24)
    front_patch(bm, 0.560, 0.716, 0.26, r2.UV_COLLAR, VT)
    # Corset lacing: 4 crossed ribbons (B) over the white panel
    for z in (0.586, 0.622, 0.658, 0.694):
        p, right, up, n = bodice_frame(z, 0.0, out=0.012)
        for s in (-1.0, 1.0):
            d = (right * 0.80 + up * (0.60 * s)).normalized()
            add_ellipsoid_frame(det, p, d, n.cross(d).normalized(), n, (0.024, 0.0045, 0.0035), r2.UV_BOW, VB, 8, 3)
    r2.build_3d_bow(bm, (0.0, -0.196, 0.546), scale=1.18, facing_back=False, low_poly=True)
    return 0.546, 14, "tpl_lolita_bell"


def geo_pinafore_jumper(bm, det):
    r2.build_bodice_mesh(bm, sleeveless=False, v_neck=False, ns=20, uv_rect=r2.UV_COLLAR, vcol=VT)
    r2.build_puff_sleeve(bm, +1, puffy=1.00, ns=20, body_vcol=VT)
    r2.build_puff_sleeve(bm, -1, puffy=1.00, ns=20, body_vcol=VT)
    r2.build_collar(bm, style="peterpan", sleeveless=False, ns=24)
    pinafore_bib_straps(bm, det)
    P = dict(z_top=0.542, z_bot=0.242, rx_top=0.162, ry_top=0.132, rx_bot=0.358, ry_bot=0.298, pleats=12,
             pleat_amp=0.056, bell_power=0.74, scallop_amp=0.008)
    build_skirt(bm, P, r2.UV_SKIRT, VF, ns=24, n_steps=4)
    Pp = dict(z_top=0.335, z_bot=0.214, rx_top=0.248, ry_top=0.206, rx_bot=0.342, ry_bot=0.286, pleats=16,
              pleat_amp=0.042, bell_power=0.88, scallop_amp=0.009)
    build_skirt(bm, Pp, r2.UV_PETTICOAT, VT, ns=24, n_steps=2)
    r2.build_waist_sash(bm, z_mid=0.542, half_h=0.019, rx=0.170, ry=0.139, ns=16, detailed=False, uv_rect=r2.UV_BODICE, vcol=VF)
    r2.build_3d_bow(bm, (0.0, -0.170, 0.744), scale=0.72, facing_back=False, low_poly=True)
    return 0.744, 12, "tpl_pinafore_overall"


def geo_tennis_pleat(bm, det):
    r2.build_bodice_mesh(bm, sleeveless=False, v_neck=True, ns=20)
    r2.build_puff_sleeve(bm, +1, puffy=0.82, fitted=True, ns=20)
    r2.build_puff_sleeve(bm, -1, puffy=0.82, fitted=True, ns=20)
    r2.build_collar(bm, style="sailor", sleeveless=False, ns=24)
    sailor_collar_stripe(bm, 0.10, 0.20, ns=24)
    P = dict(z_top=0.540, z_bot=0.238, rx_top=0.160, ry_top=0.130, rx_bot=0.352, ry_bot=0.294, pleats=16,
             pleat_amp=0.072, bell_power=0.92, scallop_amp=0.004)
    build_skirt(bm, P, r2.UV_SKIRT, VF, ns=32, n_steps=4)
    for t0, t1 in ((0.80, 0.85), (0.89, 0.94)):
        build_skirt_band(bm, P, [(t0, 1.002, 0.0), (0.5 * (t0 + t1), 1.010, 0.0), (t1, 1.002, 0.0)], r2.UV_COLLAR, VT, ns=32)
    r2.build_waist_sash(bm, z_mid=0.540, half_h=0.015, rx=0.168, ry=0.137, ns=16, uv_rect=sw("gold"), vcol=VT)
    return 0.692, 16, "tpl_sailor_puff"


def geo_princess_gown(bm, det):
    r2.build_bodice_mesh(bm, sleeveless=False, v_neck=False, ns=20)
    r2.build_puff_sleeve(bm, +1, puffy=1.14, ns=20)
    r2.build_puff_sleeve(bm, -1, puffy=1.14, ns=20)
    P = dict(z_top=0.540, z_bot=0.262, rx_top=0.168, ry_top=0.136, rx_bot=0.374, ry_bot=0.314, pleats=8,
             pleat_amp=0.060, bell_power=0.62, scallop_amp=0.042, bell_bulge=0.06)
    build_skirt(bm, P, r2.UV_SKIRT, VF, ns=32, n_steps=4)
    Pp = dict(z_top=0.362, z_bot=0.204, rx_top=0.300, ry_top=0.250, rx_bot=0.398, ry_bot=0.332, pleats=20,
              pleat_amp=0.050, bell_power=0.86, scallop_amp=0.012)
    build_skirt(bm, Pp, r2.UV_PETTICOAT, VT, ns=28, n_steps=3)
    r2.build_waist_sash(bm, z_mid=0.540, half_h=0.012, rx=0.168, ry=0.137, ns=16, detailed=False)
    r2.build_3d_bow(bm, (0.104, -0.176, 0.534), scale=1.02, facing_back=False, low_poly=True)
    for (rx, ry, z, n, r) in ((0.178, 0.148, 0.541, 30, 0.0082), (0.072, 0.068, 0.797, 18, 0.0062)):
        for c in ellipse_loop(rx, ry, z, n, cy=TORSO_CY if z < 0.7 else -0.040):
            add_ellipsoid_frame(det, c, V((1, 0, 0)), V((0, 1, 0)), V((0, 0, 1)), (r, r, r), sw("pearl"), VT, 8, 4)
    return 0.534, 8, "tpl_peterpan_puff"


def geo_winter_cape(bm, det):
    r2.build_bodice_mesh(bm, sleeveless=False, v_neck=False, ns=20)
    r2.build_puff_sleeve(bm, +1, puffy=0.85, fitted=True, ns=20)
    r2.build_puff_sleeve(bm, -1, puffy=0.85, fitted=True, ns=20)
    P = dict(z_top=0.540, z_bot=0.240, rx_top=0.162, ry_top=0.132, rx_bot=0.372, ry_bot=0.310, pleats=12,
             pleat_amp=0.050, bell_power=0.70, scallop_amp=0.006, bell_bulge=0.04)
    build_skirt(bm, P, r2.UV_SKIRT, VF, ns=28, n_steps=4)
    r2.build_waist_sash(bm, z_mid=0.540, half_h=0.014, rx=0.168, ry=0.137, ns=16, detailed=False, uv_rect=r2.UV_BODICE, vcol=VF)
    # Plush fur hem that wraps under the skirt edge
    build_skirt_band(bm, P, [(0.86, 1.000, 0.0), (0.90, 1.030, 0.0), (0.95, 1.048, 0.0), (1.0, 1.046, -0.004),
                             (1.0, 1.020, -0.020), (1.0, 0.975, -0.016)], r2.UV_PETTICOAT, VT, ns=28)
    cape_shell(bm, ns=32)
    add_closed_tube_loop(det, ellipse_loop(0.267, 0.227, 0.677, 40, cy=-0.040, wave_amp=0.014, waves=6),
                         lambda i: 0.018, r2.UV_PETTICOAT, VT, nseg=12, axis_center=(0.0, -0.040))
    add_closed_tube_loop(det, ellipse_loop(0.090, 0.082, 0.806, 32, cy=-0.040), lambda i: 0.022,
                         r2.UV_COLLAR, VT, nseg=12, axis_center=(0.0, -0.040))
    add_bow_custom(det, (0.0, -0.192, 0.786), 0.86, sw("gold"), VT)
    for s in (-1.0, 1.0):
        add_ellipsoid_frame(det, V((s * 0.024, -0.294, 0.692)), V((1, 0, 0)), V((0, 1, 0)), V((0, 0, 1)),
                            (0.020, 0.020, 0.020), r2.UV_COLLAR, VT, 10, 6)
        # cord from the bow to the pom-pom
        a, b = V((s * 0.012, -0.212, 0.770)), V((s * 0.022, -0.290, 0.706))
        d = (b - a)
        add_ellipsoid_frame(det, (a + b) * 0.5, V((1, 0, 0)), d.normalized().cross(V((1, 0, 0))).normalized(), d.normalized(),
                            (0.0035, 0.0035, d.length * 0.5), sw("gold"), VT, 6, 3)
    return 0.790, 12, "tpl_sailor_puff"


def geo_cheongsam_silk(bm, det):
    r2.build_bodice_mesh(bm, sleeveless=False, v_neck=False, ns=20)
    r2.build_puff_sleeve(bm, +1, puffy=0.96, ns=20)
    r2.build_puff_sleeve(bm, -1, puffy=0.96, ns=20)
    stand_collar(bm, r2.UV_COLLAR, VT, ns=24)
    P = dict(z_top=0.540, z_bot=0.262, rx_top=0.162, ry_top=0.132, rx_bot=0.352, ry_bot=0.292, pleats=10,
             pleat_amp=0.040, bell_power=0.74, scallop_amp=0.006)
    build_skirt(bm, P, r2.UV_SKIRT, VF, ns=28, n_steps=4)
    Pr = dict(z_top=0.300, z_bot=0.214, rx_top=0.332, ry_top=0.276, rx_bot=0.394, ry_bot=0.328, pleats=12,
              pleat_amp=0.075, bell_power=0.90, scallop_amp=0.030)
    build_skirt(bm, Pr, r2.UV_SKIRT, VF, ns=28, n_steps=2)
    r2.build_waist_sash(bm, z_mid=0.540, half_h=0.010, rx=0.166, ry=0.136, ns=16, detailed=False, uv_rect=r2.UV_BODICE, vcol=VF)
    # Gold frog clasps along the diagonal front opening
    for theta, z in ((0.16, 0.746), (0.40, 0.712), (0.66, 0.672)):
        p, right, up, n = bodice_frame(z, theta, out=0.006)
        add_ellipsoid_frame(det, p, right, up, n, (0.0095, 0.0095, 0.0085), sw("gold"), VT, 8, 4)
        for s in (-1.0, 1.0):
            add_ellipsoid_frame(det, p + right * (s * 0.020), right, up, n, (0.016, 0.0055, 0.0048), sw("gold_deep" if s > 0 else "gold"), VT, 8, 3)
    # Crisp sculpted embroidery: skirt + chest blossoms (fixed sakura/camellia colours)
    for t, th, r, pet in ((0.58, -0.38, 0.026, "blossom"), (0.80, 0.30, 0.024, "blossom_deep"), (0.70, -0.98, 0.022, "blossom"),
                          (0.64, 0.92, 0.022, "blossom"), (0.86, -0.10, 0.018, "rose")):
        if pet == "rose":
            pet = "blossom_deep"
        p, right, up, n = skirt_frame(P, t, th, out=0.008)
        add_blossom(det, p, right, up, n, r, petal=pet)
    p, right, up, n = bodice_frame(0.640, -0.42, out=0.006)
    add_blossom(det, p, right, up, n, 0.017, petal="blossom")
    return 0.640, 10, "tpl_sailor_puff"


GEOMETRY = {
    "dress_lolita_bell": geo_lolita_bell,
    "dress_pinafore_jumper": geo_pinafore_jumper,
    "dress_tennis_pleat": geo_tennis_pleat,
    "dress_princess_gown": geo_princess_gown,
    "dress_winter_cape": geo_winter_cape,
    "dress_cheongsam_silk": geo_cheongsam_silk,
}


def build_dress_object(did: str, main_subsurf: int = 1) -> Tuple[bpy.types.Object, float, int, str]:
    bm = bmesh.new()
    det = bmesh.new()
    bow_z, pleats, ao_tpl = GEOMETRY[did](bm, det)
    main = r2.finalize_smooth_mesh(bm, f"Dress_{did}", subsurf_levels=main_subsurf)
    if len(det.verts):
        dobj = r2.finalize_smooth_mesh(det, f"Det_{did}", subsurf_levels=0)
        bpy.ops.object.select_all(action="DESELECT")
        main.select_set(True)
        dobj.select_set(True)
        bpy.context.view_layer.objects.active = main
        bpy.ops.object.join()
    else:
        det.free()
    main.data.polygons.foreach_set("use_smooth", [True] * len(main.data.polygons))
    main.data.calc_loop_triangles()
    return main, bow_z, pleats, ao_tpl


def build_and_export_all() -> List[dict]:
    lm = json.loads(LANDMARKS_FILE.read_text(encoding="utf-8"))
    report = []
    for did in WAVE2_IDS:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        obj, bow_z, pleats, ao_tpl = build_dress_object(did, main_subsurf=1)
        r2.bake_dress_figurine_ao(obj, ao_tpl, bow_z, pleats)
        tris = len(obj.data.loop_triangles)
        arm = r2.create_standard_hero_armature(lm)
        r2.assign_dress_rig_weights(obj, arm, lm)
        bm = bmesh.new()
        bm.from_mesh(obj.data)
        nm = sum(1 for e in bm.edges if not e.is_manifold and not e.is_boundary)
        bm.free()
        out = ART / "Dresses" / did / f"{did}.fbx"
        kb = r2.export_rigged_fbx(arm, [obj], out)
        vc = obj.data.color_attributes[0].data
        zones = {"R": 0, "G": 0, "B": 0}
        for c in vc:
            r, g, b = c.color[0], c.color[1], c.color[2]
            zones["R" if (r >= g and r >= b) else ("G" if g >= b else "B")] += 1
        info = {"id": did, "tris": tris, "fbx_kb": kb, "non_manifold": nm, "zones": zones}
        report.append(info)
        print(f"👗 [{did}] tris={tris} fbx={kb}KB non_manifold={nm} zones={zones}")
    (OUT_HY3D / "wave2_parametric_manifest.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
    return report


# =============================================================================
# Runtime-identical tint maths + materials
# =============================================================================
def load_accents() -> Dict[str, Tuple[float, float, float]]:
    acc = {}
    for p in ITEMS_DIR.glob("*.asset"):
        t = p.read_text(encoding="utf-8", errors="ignore")
        m_id = re.search(r"^\s*id:\s*(\S+)", t, re.M)
        m_sl = re.search(r"^\s*slot:\s*(\d+)", t, re.M)
        m_a = re.search(r"accent:\s*\{r:\s*([-\d.eE]+),\s*g:\s*([-\d.eE]+),\s*b:\s*([-\d.eE]+)", t)
        if m_id and m_a and (m_sl is None or m_sl.group(1) == "0"):
            acc[m_id.group(1)] = tuple(float(x) for x in m_a.groups())
    return acc


def lerp3(a, b, t):
    return tuple(a[i] + (b[i] - a[i]) * t for i in range(3))


def zone_tints(acc) -> Tuple[Tuple[float, float, float], ...]:
    """PaperDoll3DStage.ComputeZoneTints (sRGB / gamma values)."""
    lum = acc[0] * 0.299 + acc[1] * 0.587 + acc[2] * 0.114
    fabric = lerp3(acc, (0.24, 0.22, 0.30), 0.18) if lum < 0.30 else lerp3(acc, (1.0, 1.0, 1.0), 0.10)
    trim = (1.0, 0.992, 0.976)
    accent = (1.0, 0.92, 0.72) if lum < 0.35 else lerp3(acc, (0.94, 0.42, 0.56), 0.42)
    return fabric, trim, accent


def pattern_key(i: str) -> str:
    """WardrobeStyleCatalog.PatternKeyOf."""
    if any(k in i for k in ("stripe", "sailor", "navy", "tennis")):
        return "stripe"
    if "plaid" in i:
        return "plaid"
    if any(k in i for k in ("check", "gingham", "school")):
        return "gingham"
    if any(k in i for k in ("heart", "ruby", "rose", "peach", "cherry")):
        return "heart"
    if any(k in i for k in ("lace", "lilac", "wisteria", "ivory", "pearl")):
        return "lace"
    if any(k in i for k in ("dot", "star", "candy", "berry", "sakura", "cat", "cloud", "jewel", "fruit")):
        return "polka"
    return "solid"


def wave2_texture_for(item_id: str, sil: str) -> Path:
    pk = pattern_key(item_id)
    if sil == "dress_cheongsam_silk" or pk == "solid":
        return ART / "Dresses" / sil / f"{sil}_albedo.png"
    return TEX_DIR / f"tpl_base_{pk}.png"


def s2l(c):
    return tuple((x / 12.92) if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c)


def make_zone_material(obj, tex_path: Path, fabric, trim, accent, tinted: bool = True, clay: bool = True) -> bpy.types.Material:
    mat = bpy.data.materials.new(f"_Zone_{obj.name}")
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out_n = nt.nodes.new("ShaderNodeOutputMaterial")
    bsdf = nt.nodes.new("ShaderNodeBsdfPrincipled")
    if clay:
        bsdf.inputs["Roughness"].default_value = 0.9036
        bsdf.inputs["Metallic"].default_value = 1.0
        if "Specular IOR Level" in bsdf.inputs:
            bsdf.inputs["Specular IOR Level"].default_value = 0.5
    else:
        bsdf.inputs["Roughness"].default_value = 0.85
        if "Specular IOR Level" in bsdf.inputs:
            bsdf.inputs["Specular IOR Level"].default_value = 0.22
    tex = nt.nodes.new("ShaderNodeTexImage")
    img = bpy.data.images.load(str(tex_path), check_existing=True)
    img.alpha_mode = "NONE"
    tex.image = img
    if not tinted:
        nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    else:
        ca_name = obj.data.color_attributes[0].name
        vc = nt.nodes.new("ShaderNodeAttribute")
        vc.attribute_name = ca_name
        sep = nt.nodes.new("ShaderNodeSeparateColor")
        nt.links.new(vc.outputs["Color"], sep.inputs["Color"])

        def scaled(col, chan):
            m = nt.nodes.new("ShaderNodeMix")
            m.data_type = "RGBA"
            m.inputs[6].default_value = (0, 0, 0, 1)
            lc = s2l(col)
            m.inputs[7].default_value = (lc[0], lc[1], lc[2], 1)
            nt.links.new(sep.outputs[chan], m.inputs["Factor"])
            return m.outputs[2]

        def add(a, b):
            m = nt.nodes.new("ShaderNodeMix")
            m.data_type = "RGBA"
            m.blend_type = "ADD"
            m.inputs["Factor"].default_value = 1.0
            nt.links.new(a, m.inputs[6])
            nt.links.new(b, m.inputs[7])
            return m.outputs[2]

        tint = add(add(scaled(fabric, "Red"), scaled(trim, "Green")), scaled(accent, "Blue"))
        mul = nt.nodes.new("ShaderNodeMix")
        mul.data_type = "RGBA"
        mul.blend_type = "MULTIPLY"
        mul.inputs["Factor"].default_value = 1.0
        nt.links.new(tex.outputs["Color"], mul.inputs[6])
        nt.links.new(tint, mul.inputs[7])
        nt.links.new(mul.outputs[2], bsdf.inputs["Base Color"])
    nt.links.new(bsdf.outputs["BSDF"], out_n.inputs["Surface"])
    obj.data.materials.clear()
    obj.data.materials.append(mat)
    return mat


def plump_normalize(obj) -> None:
    """Same plump ~1:1 board framing as bake_all_board_25d.bake_plump_tpl_dress (0.88 wide x 0.80 tall)."""
    vs = obj.data.vertices
    xs = [v.co.x for v in vs]
    ys = [v.co.y for v in vs]
    zs = [v.co.z for v in vs]
    cx, cy, cz = (min(xs) + max(xs)) * 0.5, (min(ys) + max(ys)) * 0.5, (min(zs) + max(zs)) * 0.5
    sx = 0.88 / max(max(xs) - min(xs), 1e-4)
    sz = 0.80 / max(max(zs) - min(zs), 1e-4)
    sy = min(sx, 0.56 / max(max(ys) - min(ys), 1e-4))
    for v in vs:
        v.co.x = (v.co.x - cx) * sx
        v.co.y = (v.co.y - cy) * sy
        v.co.z = (v.co.z - cz) * sz
    obj.data.update()


_BOARD_SCENE_READY = {"done": False}


def setup_board_scene() -> None:
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_EEVEE"
    sc.render.resolution_x = 512
    sc.render.resolution_y = 512
    sc.render.film_transparent = True
    sc.view_settings.view_transform = "Standard"
    world = bpy.data.worlds.new("Board25DWorld")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (1.0, 0.96, 0.98, 1.0)
    world.node_tree.nodes["Background"].inputs[1].default_value = 1.12
    sc.world = world
    sun_d = bpy.data.lights.new("BSun", "SUN")
    sun_d.energy = 2.5
    sun = bpy.data.objects.new("BSun", sun_d)
    sc.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(36), math.radians(-22), math.radians(-26))
    cam_d = bpy.data.cameras.new("BCam")
    cam_d.type = "ORTHO"
    cam_d.ortho_scale = 1.12
    cam = bpy.data.objects.new("BCam", cam_d)
    sc.collection.objects.link(cam)
    pitch = math.radians(20.0)
    cam.location = (0.0, -3.2 * math.cos(pitch), 3.2 * math.sin(pitch))
    cam.rotation_euler = (V((0, 0, 0)) - cam.location).to_track_quat("-Z", "Y").to_euler()
    sc.camera = cam


def render_board(out_512: Optional[Path], out_256: Optional[Path], sat_boost: float = 1.04) -> np.ndarray:
    sc = bpy.context.scene
    tmp = OUT_HY3D / "_w2_board_tmp.png"
    sc.render.filepath = str(tmp)
    bpy.ops.render.render(write_still=True)
    im = bpy.data.images.load(str(tmp))
    px = np.empty(512 * 512 * 4, dtype=np.float32)
    im.pixels.foreach_get(px)
    bpy.data.images.remove(im)
    tmp.unlink(missing_ok=True)
    rgba = np.flipud(px.reshape((512, 512, 4))).copy()
    rgb = rgba[..., :3]
    luma = rgb[..., 0:1] * 0.299 + rgb[..., 1:2] * 0.587 + rgb[..., 2:3] * 0.114
    rgba[..., :3] = np.clip(luma + (rgb - luma) * sat_boost, 0.0, 1.0)
    final = hy3d.add_double_comic_outline(rgba, ink_px=5.2, white_px=6.5)
    if out_512 is not None:
        hy3d.save_rgba_png(final, out_512)
    icon = 0.25 * (final[0::2, 0::2] + final[0::2, 1::2] + final[1::2, 0::2] + final[1::2, 1::2])
    if out_256 is not None:
        hy3d.save_rgba_png(icon, out_256)
    return icon


def board_object_for_wave2(did: str) -> bpy.types.Object:
    obj, *_ = build_dress_object(did, main_subsurf=2)
    r2.bake_dress_figurine_ao(obj, "tpl_sailor_puff", 0.6, 12)
    plump_normalize(obj)
    return obj


def board_object_for_starter(tpl: str) -> bpy.types.Object:
    bm = bmesh.new()
    r2._build_dress_geometry(bm, tpl, is_lod1=False)
    obj = r2.finalize_smooth_mesh(bm, f"Tpl25D_{tpl}", subsurf_levels=2)
    plump_normalize(obj)
    return obj


def render_wave2_boards() -> List[np.ndarray]:
    m = json.loads(WAVE2_MANIFEST.read_text(encoding="utf-8"))
    acc = load_accents()
    groups: Dict[str, List[dict]] = {}
    for e in m["board25dWave2Dresses"]:
        if e["silhouette"] in WAVE2_IDS:
            groups.setdefault(e["silhouette"], []).append(e)
    tiles = []
    for did in WAVE2_IDS:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        obj = board_object_for_wave2(did)
        setup_board_scene()
        # Silhouette studio icon (demo tint from the first manifest entry)
        for k, e in enumerate(groups.get(did, [])):
            iid = e["itemId"]
            a = acc.get(iid)
            if a is None:
                h = e["hexColor"].lstrip("#")
                a = tuple(int(h[j:j + 2], 16) / 255.0 for j in (0, 2, 4))
            fab, trim, accn = zone_tints(a)
            make_zone_material(obj, wave2_texture_for(iid, did), fab, trim, accn)
            tiles.append(render_board(ROOT / e["board25dPath"], ROOT / e["iconPath"]))
            if k == 0:
                render_board(None, ART / "Dresses" / did / f"{did}_icon.png")
        print(f"🎨 [{did}] {len(groups.get(did, []))} Wave-2 Board25D + icons re-rendered")
    return tiles


# Single-Source-of-Truth archetype resolution: parsed directly from PaperDoll3DStage.cs & WardrobeStyleCatalog.cs
def _parse_cs_hashset(path: Path, var_name: str) -> set:
    src = path.read_text(encoding="utf-8")
    m = re.search(rf"{var_name}\s*=\s*new\s+HashSet<string>[^{{]*\{{([^}}]*)\}}", src, re.S)
    return set(re.findall(r'"([^"]+)"', m.group(1))) if m else set()


_PD_CS = ROOT / "Assets/DressSort/Scripts/View/PaperDoll3DStage.cs"
_WSC_CS = ROOT / "Assets/DressSort/Scripts/Data/WardrobeStyleCatalog.cs"

SAILOR = _parse_cs_hashset(_PD_CS, "SailorDressIds")
LOLITA = _parse_cs_hashset(_PD_CS, "LolitaBellIds")
PINAFORE = _parse_cs_hashset(_PD_CS, "PinaforeOverallIds")
SLEEVELESS = _parse_cs_hashset(_PD_CS, "SleevelessIds")
TIERED = _parse_cs_hashset(_PD_CS, "TieredCakeIds")
ARTCDN_SETS = {
    "dress_lolita_bell": _parse_cs_hashset(_WSC_CS, "ArtCdnLolitaIds"),
    "dress_pinafore_jumper": _parse_cs_hashset(_WSC_CS, "ArtCdnPinaforeIds"),
    "dress_tennis_pleat": _parse_cs_hashset(_WSC_CS, "ArtCdnTennisIds"),
    "dress_princess_gown": _parse_cs_hashset(_WSC_CS, "ArtCdnPrincessIds"),
    "dress_winter_cape": _parse_cs_hashset(_WSC_CS, "ArtCdnWinterCapeIds"),
    "dress_cheongsam_silk": _parse_cs_hashset(_WSC_CS, "ArtCdnCheongsamIds"),
}
RES_BOARD25D_SET = _parse_cs_hashset(_WSC_CS, "ResourcesBoard25DDresses")
GOLD6_SET = {"teal_sailor", "black_ribbon", "pink_gingham", "lemon_print", "orange_slice", "ivory_lace"}


def render_synced_starter_boards() -> List[np.ndarray]:
    """Re-render all 16 non-Gold6 Resources/Dress3D/Board25D/dress_*.png + sunflower strictly from C# 3D doll truth."""
    acc = load_accents()
    targets: List[Tuple[str, Path, Optional[Path]]] = []
    res_b25_dir = ROOT / "Assets/DressSort/Resources/Dress3D/Board25D"
    for iid in sorted(RES_BOARD25D_SET - GOLD6_SET):
        targets.append((iid, res_b25_dir / f"dress_{iid}.png", None))
    targets.append(("sunflower", ART / "Board25D" / "sunflower.png", ART / "Icons" / "sunflower.png"))

    by_shape: Dict[Tuple[str, str], List[Tuple[str, Path, Optional[Path]]]] = {}
    for item in targets:
        by_shape.setdefault(starter_style(item[0]), []).append(item)

    tiles = []
    for (kind, shape), group in by_shape.items():
        bpy.ops.wm.read_factory_settings(use_empty=True)
        obj = board_object_for_wave2(shape) if kind == "wave2" else board_object_for_starter("tpl_" + shape)
        setup_board_scene()
        for iid, out_512, out_256 in group:
            a = acc.get(iid, (0.95, 0.65, 0.74))
            if kind == "wave2":
                tex = wave2_texture_for(iid, shape)
                fab, trim, accn = zone_tints(a)
                make_zone_material(obj, tex, fab, trim, accn)
            else:
                bespoke = "strawberry" if iid in ("berry_buns", "candy_berry") else iid
                bp = TEX_DIR / f"tpl_{bespoke}.png"
                if bp.is_file():
                    make_zone_material(obj, bp, (1, 1, 1), (1, 1, 1), (1, 1, 1), tinted=False)
                else:
                    fab, trim, accn = zone_tints(a)
                    make_zone_material(obj, TEX_DIR / f"tpl_base_{pattern_key(iid)}.png", fab, trim, accn)
            tiles.append(render_board(out_512, out_256))
            print(f"🎯 synced [{iid}] <- {kind}:{shape} -> {out_512.name}")
    return tiles


def starter_style(iid: str):
    for sil, ids in ARTCDN_SETS.items():
        if iid in ids:
            return ("wave2", sil)
    sleeveless = iid in SLEEVELESS
    if iid in SAILOR:
        arch = "sailor_puff"
    elif iid in PINAFORE:
        arch = "pinafore_overall"
    elif sleeveless:
        arch = "sleeveless_a"
    elif iid in LOLITA:
        arch = "lolita_bell"
    elif iid in TIERED:
        arch = "tiered_cake"
    else:
        arch = "peterpan_puff"
    return ("starter", arch)


def render_starter_icons(ids: List[str]) -> List[np.ndarray]:
    acc = load_accents()
    by_shape: Dict[Tuple[str, str], List[str]] = {}
    for iid in ids:
        by_shape.setdefault(starter_style(iid), []).append(iid)
    tiles = []
    for (kind, shape), group in by_shape.items():
        bpy.ops.wm.read_factory_settings(use_empty=True)
        obj = board_object_for_wave2(shape) if kind == "wave2" else board_object_for_starter("tpl_" + shape)
        setup_board_scene()
        for iid in group:
            a = acc.get(iid, (0.95, 0.65, 0.74))
            if kind == "wave2":
                tex = wave2_texture_for(iid, shape)
                fab, trim, accn = zone_tints(a)
                make_zone_material(obj, tex, fab, trim, accn)
            else:
                bespoke = "strawberry" if iid in ("berry_buns", "candy_berry") else iid
                bp = TEX_DIR / f"tpl_{bespoke}.png"
                if bp.is_file():
                    make_zone_material(obj, bp, (1, 1, 1), (1, 1, 1), (1, 1, 1), tinted=False)
                else:
                    fab, trim, accn = zone_tints(a)
                    make_zone_material(obj, TEX_DIR / f"tpl_base_{pattern_key(iid)}.png", fab, trim, accn)
            tiles.append(render_board(None, ART / "Icons" / f"{iid}.png"))
            print(f"🧸 icon [{iid}] <- {kind}:{shape}")
    return tiles


def save_grid(tiles: List[np.ndarray], cols: int, out: Path, bg=(0.85, 0.80, 0.84)) -> None:
    if not tiles:
        return
    h, w = tiles[0].shape[:2]
    rows = math.ceil(len(tiles) / cols)
    grid = np.zeros((rows * h, cols * w, 4), dtype=np.float32)
    grid[..., :3] = bg
    grid[..., 3] = 1.0
    for i, t in enumerate(tiles):
        r, c = divmod(i, cols)
        a = t[..., 3:4]
        grid[r * h:(r + 1) * h, c * w:(c + 1) * w, :3] = np.array(bg) * (1 - a) + t[..., :3] * a
    out.parent.mkdir(parents=True, exist_ok=True)
    hy3d.save_rgba_png(grid, out)
    print(f"🖼️ {out}")


# =============================================================================
# 12-silhouette doll QA (Mode-B style outline)
# =============================================================================
def outline_mat():
    m = bpy.data.materials.new("_Outline")
    m.use_nodes = True
    m.use_backface_culling = True
    nt = m.node_tree
    nt.nodes.clear()
    o = nt.nodes.new("ShaderNodeOutputMaterial")
    e = nt.nodes.new("ShaderNodeEmission")
    e.inputs["Color"].default_value = (0.085, 0.025, 0.032, 1.0)
    nt.links.new(e.outputs["Emission"], o.inputs["Surface"])
    return m


def add_outline(obj, w=0.0042):
    obj.data.materials.append(outline_mat())
    s = obj.modifiers.new("Hull", "SOLIDIFY")
    s.thickness = w
    s.offset = 1.0
    s.use_flip_normals = True
    s.material_offset = len(obj.data.materials) - 1
    s.use_even_offset = False


def doll_tile(dress_fbx: Path, tex: Path, tint, tinted: bool, sleeveless: bool, yaw: float = 0.0, size: int = 384) -> np.ndarray:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=str(MODELS_DIR / "hero_chibi_rig.fbx"))
    rig = [o for o in bpy.context.scene.objects if o.type == "ARMATURE"][0]
    for o in list(bpy.context.scene.objects):
        if o.type != "MESH":
            continue
        if "TorsoInner" in o.name or ("UpperArms" in o.name and not sleeveless):
            bpy.data.objects.remove(o, do_unlink=True)
            continue
        make_zone_material(o, TEX_DIR / "body_skin.png", (1, 1, 1), (1, 1, 1), (1, 1, 1), tinted=False, clay=False)
        add_outline(o)
    for path, texp, is_dress in ((MODELS_DIR / "hair_apricot.fbx", TEX_DIR / "hair_apricot.png", False), (dress_fbx, tex, True)):
        before = set(bpy.context.scene.objects)
        bpy.ops.import_scene.fbx(filepath=str(path))
        for o in list(bpy.context.scene.objects):
            if o in before:
                continue
            if o.type == "ARMATURE":
                bpy.data.objects.remove(o, do_unlink=True)
            elif o.type == "MESH":
                o.parent = rig
                for md in o.modifiers:
                    if md.type == "ARMATURE":
                        md.object = rig
                if is_dress:
                    f, t, a = tint
                    make_zone_material(o, texp, f, t, a, tinted=tinted, clay=False)
                    add_outline(o)
                else:
                    make_zone_material(o, texp, (1, 1, 1), (1, 1, 1), (1, 1, 1), tinted=False, clay=False)
                    add_outline(o, 0.0032)
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_EEVEE"
    sc.render.resolution_x = size
    sc.render.resolution_y = size
    sc.render.film_transparent = True
    sc.view_settings.view_transform = "Standard"
    world = bpy.data.worlds.new("W")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (1.0, 0.96, 0.98, 1.0)
    world.node_tree.nodes["Background"].inputs[1].default_value = 1.15
    sc.world = world
    sun_d = bpy.data.lights.new("S", "SUN")
    sun_d.energy = 2.4
    sun = bpy.data.objects.new("S", sun_d)
    sc.collection.objects.link(sun)
    sun.rotation_euler = (math.radians(36), math.radians(-22), math.radians(-26))
    cd = bpy.data.cameras.new("C")
    cd.type = "ORTHO"
    cd.ortho_scale = 0.98
    cam = bpy.data.objects.new("C", cd)
    sc.collection.objects.link(cam)
    sc.camera = cam
    tgt = V((0.0, -0.02, 0.56))
    yr, pr = math.radians(yaw), math.radians(6.0)
    cam.location = (3.8 * math.cos(pr) * math.sin(yr), tgt.y - 3.8 * math.cos(pr) * math.cos(yr), tgt.z + 3.8 * math.sin(pr))
    cam.rotation_euler = (tgt - cam.location).to_track_quat("-Z", "Y").to_euler()
    tmp = OUT_HY3D / "_w2_doll_tmp.png"
    sc.render.filepath = str(tmp)
    bpy.ops.render.render(write_still=True)
    im = bpy.data.images.load(str(tmp))
    px = np.empty(size * size * 4, dtype=np.float32)
    im.pixels.foreach_get(px)
    bpy.data.images.remove(im)
    tmp.unlink(missing_ok=True)
    rgba = np.flipud(px.reshape((size, size, 4)))
    bg = np.array([0.97, 0.93, 0.94], dtype=np.float32)
    a = rgba[..., 3:4]
    return np.concatenate([bg * (1 - a) + rgba[..., :3] * a, np.ones((size, size, 1), dtype=np.float32)], axis=-1)


def render_qa_sheet() -> None:
    acc = load_accents()
    white = ((1, 1, 1), (1, 1, 1), (1, 1, 1))
    spec = [
        ("tpl_sailor_puff", "teal_sailor", MODELS_DIR / "tpl_sailor_puff.fbx", TEX_DIR / "tpl_teal_sailor.png", False, False),
        ("tpl_peterpan_puff", "pink_gingham", MODELS_DIR / "tpl_peterpan_puff.fbx", TEX_DIR / "tpl_pink_gingham.png", False, False),
        ("tpl_sleeveless_a", "coral_sun", MODELS_DIR / "tpl_sleeveless_a.fbx", TEX_DIR / "tpl_base_solid.png", True, True),
        ("tpl_tiered_cake", "black_ribbon", MODELS_DIR / "tpl_tiered_cake.fbx", TEX_DIR / "tpl_black_ribbon.png", False, False),
        ("tpl_lolita_bell", "festival_hydrangea", MODELS_DIR / "tpl_lolita_bell.fbx", TEX_DIR / "tpl_base_solid.png", True, False),
        ("tpl_pinafore_overall", "blueberry", MODELS_DIR / "tpl_pinafore_overall.fbx", TEX_DIR / "tpl_base_polka.png", True, True),
        ("dress_cheongsam_silk", "camellia", None, None, True, False),
        ("dress_lolita_bell", "ruby_heart", None, None, True, False),
        ("dress_pinafore_jumper", "pinafore_navy_school", None, None, True, False),
        ("dress_tennis_pleat", "tennis_sakura_pink", None, None, True, False),
        ("dress_princess_gown", "sapphire_star", None, None, True, False),
        ("dress_winter_cape", "maple_coat", None, None, True, False),
    ]
    tiles = []
    for sil, iid, fbx, tex, tinted, sleeveless in spec:
        a = acc.get(iid, (0.9, 0.5, 0.6))
        if fbx is None:
            fbx = ART / "Dresses" / sil / f"{sil}.fbx"
            tex = wave2_texture_for(iid, sil)
        tint = zone_tints(a) if tinted else white
        tiles.append(doll_tile(fbx, tex, tint, tinted, sleeveless))
    save_grid(tiles, 4, TMP / "qa_all12_dresses_gold.png", bg=(0.97, 0.93, 0.94))


def parse_args():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    ap = argparse.ArgumentParser()
    for f in ("all", "build", "board", "starter_icons", "sync_starter_boards", "qa"):
        ap.add_argument("--" + f.replace("_", "-"), action="store_true")
    return ap.parse_args(argv)


STARTER_ICON_IDS = [
    "berry_buns", "black_gold", "candy_berry", "candy_blueberry", "candy_grape", "cocoa_bow", "coral_pearl", "cream_cat",
    "cream_collar", "festival_hydrangea", "fruit_mango", "fruit_melon", "fruit_plum", "honey_amber", "lemon_raincoat",
    "macaron_lemon", "macaron_pistachio", "macaron_sky", "mint_latte", "rose_wine", "sea_coral", "sea_navy", "sea_peach",
    "starfish_dress",
]


def main() -> int:
    a = parse_args()
    if a.all or a.build:
        build_and_export_all()
    if a.all or a.board:
        save_grid(render_wave2_boards(), 10, TMP / "qa_p1_board25d_wave2.png")
    if a.all or a.starter_icons:
        save_grid(render_starter_icons(STARTER_ICON_IDS), 8, TMP / "qa_starter_icons.png")
    if a.all or a.sync_starter_boards:
        save_grid(render_synced_starter_boards(), 6, TMP / "qa_synced_starter_boards.png")
    if a.all or a.qa:
        render_qa_sheet()
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
