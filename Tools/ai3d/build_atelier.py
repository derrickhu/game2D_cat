"""Blender 5.2 --background --factory-startup --python-exit-code 1 --python
Tools/ai3d/build_atelier.py [-- item_id ...]. Only writes wearable meshes.
One armature / one skinned surface; the board atlas and level IDs are inputs only.
"""

import sys
from pathlib import Path
from math import atan2, cos, sin, exp, pi, sqrt
from typing import NamedTuple
import bpy
from mathutils.bvhtree import BVHTree
from mathutils import Euler

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import build_wave2_dresses as w  # noqa: E402
from build_wave2_dresses import V, VT, VB, VF, r2  # noqa: E402
import atelier_boutique as boutique  # noqa: E402

# Bind landmarks for hero_chibi_rig, independent of the original offline AI export.
RIG = {
    "height": 1.5,
    "neck_z": 0.8013,
    "neck_rx": 0.1792,
    "shoulder_z": 0.7263,
    "shoulder_x": 0.168,
    "hand_x": 0.3917,
    "hand_z": 0.4681,
    "pelvis_z": 0.4327,
    "hip_x": 0.105,
    "hem_z": 0.255,
    "torso_cy": -0.0531,
    "back_y": 0.0786,
    "head_top": 1.5,
    "head_h": 0.6987,
    "head_w": 0.6524,
    "head_cy": 0.0,
}


class Look(NamedTuple):
    id: str
    top: str
    skirt: str
    surface: str
    cloth: str
    trim: str
    ribbon: str
    motif: str
    hem: str


SWATCHES = [
    "velvet",
    "fur",
    "satin",
    "metal",
    "cotton",
    "lace",
    "gingham",
    "dots",
    "stripe",
    "denim",
    "plaid",
    "citrus",
    "silk",
    "felt",
    "binding",
    "pinstripe",
    "green",
    "eyelet",
    "buttercream",
]
STARTERS = {
    "teal_sailor",
    "strawberry",
    "honey_bow",
    "grape_school",
    "black_ribbon",
    "cherry_red",
    "cape_berry_velvet",
}
GOLD, CREAM, GREEN, BLUSH = "FFBF37", "FFF0D5", "70AC39", "FF9AB2"
SIDES = (-1, 1)


# Keep temporary swatches in disjoint UV islands until subdivision is finished.
class Parts:
    def __init__(self, bm, look):
        self.bm = bm
        self.look = look
        self.swatches = []
        self.waist_pins = set()

    def patch(self, color, surface="cotton", motion=0):
        key = (color, surface, motion)
        if key not in self.swatches:
            self.swatches.append(key)
        u = 2 + self.swatches.index(key)
        return (u, 0.0, u + 0.25, 1.0)

    def pin_to_waist(self, start):
        """Preserve sewn details through mesh joining via the temporary swatch UV."""
        uv = self.bm.loops.layers.uv.active
        self.bm.faces.ensure_lookup_table()
        for index in range(start, len(self.bm.faces)):
            for lp in self.bm.faces[index].loops:
                color, kind, _ = self.swatches[int(lp[uv].uv.x) - 2]
                lp[uv].uv.x = self.patch(color, kind, "pin")[0] + .125

    def oval(self, pos, radii, color, tilt=0, surface="cotton", motion=0, n=10, yaw=0):
        m = Euler((0, tilt, yaw)).to_matrix()
        w.add_ellipsoid_frame(
            self.bm,
            V(pos),
            *[m.col[k] for k in range(3)],
            radii,
            self.patch(color, surface, motion),
            VF,
            n,
            max(4, n // 2),
        )

    def bead(self, pos, size, color=GOLD, surface="metal", n=10):
        self.oval(pos, (size, size * 0.83, size), color, surface=surface, n=n)

    def cord(self, points, radius, color, surface="satin", sides=7, motion=0):
        # Tubular embroidery with a parallel transported cross section.
        path = list(map(V, points))
        rings = []
        axis = V((0, -1, 0))
        for j, p in enumerate(path):
            t = (path[min(j + 1, len(path) - 1)] - path[max(0, j - 1)]).normalized()
            u = t.cross(axis).normalized()
            axis = u.cross(t).normalized()
            r = radius(j / (len(path) - 1)) if callable(radius) else radius
            rings.append(
                [p + r * (cos(i * 2 * pi / sides) * u - sin(i * 2 * pi / sides) * axis) for i in range(sides)]
            )
        r2._add_revolved_tube(self.bm, rings, self.patch(color, surface, motion), VF, closed_u=True)

    def bow(self, pos, scale=1, color=None):
        x, y, z = pos
        color = color or self.look.ribbon
        for s in SIDES:
            # broad pinched loops and two down-swept, tapered ribbon tails
            r2._add_ellipsoid_part(
                self.bm,
                (x + s * 0.062 * scale, y, z + 0.008 * scale),
                (0.063 * scale, 0.032 * scale, 0.053 * scale),
                (0, -s * 0.14, s * 0.22),
                self.patch(color, "satin", "loop"),
                VB,
                u_seg=14,
                v_seg=8,
                pinch_x=s * 0.38,
            )
            rows = []
            for k in range(8):
                u = k / 7
                dx = 0.019 + 0.035 * u
                dy = 0.012 - 0.014 * sin(pi * u) - 0.127 * max(0, (0.55 - z + 0.117 * u) / 0.117)
                width = (0.018 + 0.020 * u) * (0.02 if k in (0, 7) else 1)
                rows.append(
                    [
                        (
                            x + scale * (s * dx + width * cos(i * pi / 5)),
                            y + scale * (dy + min(0.015, width) * sin(i * pi / 5)),
                            z - scale * (0.008 + 0.113 * u + s * 0.010 * cos(i * pi / 5)),
                        )
                        for i in range(10)
                    ]
                )
            r2._add_revolved_tube(self.bm, rows[::-1], self.patch(color, "satin", "tail"), VB, closed_u=True)
        self.oval(
            (x, y - 0.012 * scale, z), (0.033 * scale, 0.032 * scale, 0.04 * scale), color, surface="satin", n=14
        )

    def flower(self, pos, r, color, petals=5, center=GOLD, leaves=False):
        x, y, z = pos
        if leaves:
            for s in SIDES:
                self.oval(
                    (x + s * r * 0.88, y + 0.006, z - r * 0.38),
                    (r * 0.56, r * 0.176, r * 0.25),
                    GREEN,
                    s * 0.45,
                    n=8,
                )
        for k in range(petals):
            t = 2 * pi * k / petals
            self.oval(
                (x + r * 0.56 * sin(t), y, z + r * 0.56 * cos(t)),
                (r * (0.395 if petals < 7 else 0.25), r * 0.27, r * 0.55),
                color,
                t,
                surface="satin",
                n=8 if r < 0.06 else 10,
            )
        self.bead((x, y - r * 0.208, z), r * 0.32, center, n=8)

    def star(self, pos, r, color=GOLD):
        x, y, z = pos
        rings = []
        for scale, depth in ((0.18, -0.28), (0.89, -0.07), (1, 0.055), (0.76, 0.24), (0.002, 0.369)):
            row = []
            for i in range(20):
                a = i * pi / 10
                rad = scale * r * (1, 0.703, 0.515, 0.703)[i % 4]
                row.append((x + rad * sin(a), y - r * depth, z + rad * cos(a)))
            rings.append(row)
        r2._add_revolved_tube(self.bm, rings, self.patch(color, "metal"), VB, closed_u=True, flip_normal=True)

    def fruit(self, pos, r, kind):
        x, y, z = pos
        red = "E21E3D" if kind != "peach" else ("E75F71" if self.look.id == "pinafore_coral_peach" else "FF8874")
        if kind == "lemon":
            self.oval(pos, (r * 0.86, r * 0.54, r), "FFBC14", 0.56, n=14)
        elif kind == "apple":
            self.oval(pos, (r, r * 0.5, r * 0.97), red, n=16)
            self.cord([(x, y, z + r * 0.87), (x - 0.009, y, z + r * 1.23)], 0.007, "835134")
            self.oval((x - r * 0.48, y - r * 0.4, z + r * 0.38), (0.010, 0.008, 0.022), "FFB493", 0.68)
        else:
            for s in SIDES:
                self.oval((x + s * 0.22 * r, y, z), (0.76 * r, 0.54 * r, 0.95 * r), red, s * 0.19, n=14)
            if kind == "strawberry":
                for a, b in [(-0.48, 0.24), (0.48, 0.24), (-0.30, -0.29), (0.30, -0.29), (0, -0.64), (0, 0.24)]:
                    self.oval(
                        (x + a * r, y - r * (0.51 - 0.205 * b * b), z + b * r),
                        (0.065 * r, 0.08 * r, 0.107 * r),
                        CREAM,
                        n=7,
                    )
        leaves = range(-2, 3) if kind == "strawberry" else (1,)
        for k in leaves:
            a = k * 0.65 if kind == "strawberry" else 1.0
            self.oval(
                (
                    x + 0.46 * r * sin(a),
                    y - 0.24 * r,
                    z + r * (0.93 - 0.38 * cos(a) if kind == "strawberry" else 1.06),
                ),
                (0.19 * r, 0.15 * r, 0.52 * r),
                GREEN,
                -a,
                n=8,
            )

    def snow(self, pos, r):
        x, y, z = pos
        for j in range(6):
            t = j * pi / 3
            self.oval(
                (x + r * 0.47 * sin(t), y, z + r * 0.47 * cos(t)),
                (0.13 * r, 0.15 * r, 0.61 * r),
                "D6F4FF",
                t,
                n=8,
            )
            for s in SIDES:
                self.oval(
                    (x + r * 0.67 * sin(t + s * 0.24), y, z + r * 0.67 * cos(t + s * 0.24)),
                    (0.098 * r, 0.10 * r, 0.29 * r),
                    "CCEBFF",
                    t + s * 0.77,
                    n=7,
                )
        self.bead((x, y - 0.014, z), r * 0.25, "F9FEFF")


def ring(bm, rows, n, zone, uv, flutes=12, cut=None):
    points = []
    for z, rx, ry, amp, wave in rows:
        row = []
        for j in range(n):
            a = -pi + j * 2 * pi / n
            if cut:
                t = max(0, min(1, (0.546 - z) / 0.246))
                delta, lift = fold(cut, a, t, 0)
                rd = rx + delta * min(1, amp / 0.08)
                row.append((rd * sin(a), -0.04 - (ry / rx) * rd * cos(a), z + lift))
                continue
            p = cos(flutes * a)
            puff = p - 0.165 * cos(flutes * 2 * a)
            rad = 1 + amp * puff
            row.append((rx * rad * sin(a), -0.04 - ry * rad * cos(a), z - wave * p))
        points.append(row)
    r2._add_revolved_tube(bm, points, uv, zone, closed_u=True)


def cape(bm, det, parts):
    look = parts.look
    r2.build_bodice_mesh(bm, sleeveless=False, v_neck=False, ns=16)
    for s in [-1, 1]:
        r2.build_puff_sleeve(bm, s, puffy=0.85, fitted=True, ns=12)
    # A rounded bell, curved ridges right from the waist and a turned-under hem.
    ring(
        det,
        [
            (0.288, 0.202, 0.17, 0.02, 0),
            (0.247, 0.34, 0.288, 0.07, 0.015),
            (0.252, 0.364, 0.303, 0.082, 0.016),
            (0.275, 0.365, 0.304, 0.09, 0.015),
            (0.315, 0.356, 0.292, 0.102, 0.013),
            (0.37, 0.333, 0.268, 0.114, 0.010),
            (0.445, 0.28, 0.224, 0.126, 0.006),
            (0.502, 0.215, 0.174, 0.103, 0.002),
            (0.536, 0.162, 0.131, 0.04, 0),
            (0.548, 0.14, 0.113, 0.015, 0),
        ],
        108,
        VF,
        r2.UV_SKIRT,
        cut=CUTS[look.skirt],
    )
    ring(
        det,
        [
            (0.267, 0.323, 0.273, 0.067, 0.014),
            (0.229, 0.332, 0.285, 0.081, 0.015),
            (0.214, 0.353, 0.297, 0.087, 0.016),
            (0.214, 0.373, 0.317, 0.087, 0.016),
            (0.226, 0.39, 0.332, 0.085, 0.016),
            (0.251, 0.398, 0.336, 0.084, 0.016),
            (0.272, 0.394, 0.331, 0.083, 0.016),
            (0.293, 0.381, 0.319, 0.083, 0.015),
            (0.302, 0.363, 0.30, 0.081, 0.013),
            (0.293, 0.337, 0.28, 0.081, 0.011),
        ],
        108,
        VT,
        r2.UV_PETTICOAT,
        cut=CUTS[look.skirt],
    )
    r2.build_waist_sash(
        bm, z_mid=0.541, half_h=0.022, rx=0.167, ry=0.134, ns=16, detailed=True, uv_rect=r2.UV_BODICE, vcol=VF
    )
    ring(
        bm,
        [
            (0.658, 0.248, 0.195, 0.01, 0.003),
            (0.63, 0.295, 0.23, 0.027, 0.007),
            (0.681, 0.287, 0.218, 0.028, 0.006),
            (0.736, 0.246, 0.191, 0.026, 0.004),
            (0.783, 0.172, 0.147, 0.012, 0),
            (0.805, 0.09, 0.08, 0, 0),
        ],
        28,
        VF,
        r2.UV_BODICE,
        8,
    )
    pts = w.ellipse_loop(0.282, 0.22, 0.637, 48, cy=-0.04, wave_amp=0.021, waves=8)
    for j, p in enumerate(pts):
        a = j * 2 * pi / 48 - pi
        p.z += 0.04 * exp(-((a / 0.24) ** 2)) - 0.005 * cos(8 * a)
    w.add_closed_tube_loop(
        det,
        pts,
        lambda j: (0.029 if look.skirt == "fur" else 0.012) + 0.0008 * cos(16 * j * pi / 48),
        r2.UV_PETTICOAT,
        VT,
        8,
        (0, -0.04),
    )
    pts = w.ellipse_loop(0.128, 0.119, 0.802, 36, cy=-0.04)
    for j, p in enumerate(pts):
        p.z -= 0.019 * (0.5 - 0.5 * cos(2 * pi * j / 36)) ** 2
    w.add_closed_tube_loop(
        det, pts, lambda j: 0.041 if look.skirt == "fur" else 0.025, r2.UV_COLLAR, VT, 8, (0, -0.04)
    )
    if look.motif == "cords":
        # Rolled velvet bow with open loops, knotted center, curved ties and cream tufted tips.
        for s in (-1, 1):
            pts = []
            for i in range(24):
                a = 2 * pi * i / 24
                dx = 0.059 + 0.052 * cos(a)
                pts.append(
                    V(
                        (
                            s * dx,
                            -0.262 + 0.021 * cos(a) - 0.011 * sin(a),
                            0.740 + 0.015 * cos(a) + 0.036 * sin(a) * (1 + 0.24 * cos(a)),
                        )
                    )
                )
            w.add_closed_tube_loop(
                det,
                pts,
                lambda j: 0.0185 + 0.0025 * cos(j * 2 * pi / 24),
                parts.patch(look.ribbon, "satin", "loop"),
                VB,
                8,
                (0, 0.30),
            )
            ribbon = []
            for k in range(10):
                t = k / 9
                x = s * (0.011 + 0.057 * t + 0.004 * sin(pi * t))
                y = -0.259 - 0.049 * sin(pi * t * 0.72)
                z = 0.732 - 0.137 * t
                ribbon.append(
                    [
                        (x + (0.016 + 0.004 * t) * cos(i * 2 * pi / 10), y + 0.014 * sin(i * 2 * pi / 10), z)
                        for i in range(10)
                    ]
                )
            r2._add_revolved_tube(
                det, ribbon[::-1], parts.patch(look.ribbon, "satin", "tail"), VB, closed_u=True
            )
            r2._add_ellipsoid_part(
                det,
                (s * 0.069, -0.299, 0.586),
                (0.038, 0.038, 0.04),
                (0, 0, 0),
                parts.patch(look.trim, "fur", "drop"),
                VT,
                u_seg=12,
                v_seg=8,
            )
        r2._add_ellipsoid_part(
            det, (0, -0.294, 0.742), (0.033, 0.026, 0.033), (0, 0, 0), r2.UV_BOW, VB, u_seg=12, v_seg=8
        )
    elif look.motif == "snow":
        parts.snow((0, -.283, .71), .092)
    elif look.motif == "star":
        parts.star((0, -0.244, 0.72), 0.079)
    elif look.motif == "maple":
        for j in range(-2, 3):
            parts.oval(
                (0.038 * sin(j * 0.7), -0.246, 0.70 + 0.04 * cos(j * 0.7)),
                (0.023, 0.014, 0.060),
                look.ribbon,
                j * 0.7,
            )
    elif look.motif in ("bow", "waist"):
        parts.bow((0, -.305 if look.id=="cape_cream_snow" else -.26, .706), .92)
    if look.id == "cape_plum_night":
        for s in SIDES:
            for j in range(2):
                parts.star((s*(.114+.073*j),-.264+.059*j,.685+.016*j),.033-.005*j)
    if look.motif in ("buttons", "brass") or look.hem == "brass" or look.id == "cape_sakura_fluff":
        shell = BVHTree.FromBMesh(det)
        cream = look.id in ("cape_cream_snow","cape_sakura_fluff")
        for z in ((.46,.368) if cream else (.60,.49,.39)):
            for s in SIDES if look.motif == "brass" or look.id in ("cape_ink_gold","cape_sakura_fluff") else [0]:
                x = 0.044 * s
                hit = shell.ray_cast(V((x, -1, z)), V((0, 1, 0)))[0]
                parts.bead((x, hit.y - 0.008 if hit is not None else -0.18,z), .028 if cream else .023, CREAM if cream else look.ribbon)
    if look.hem == "snow":
        shell = BVHTree.FromBMesh(det)
        start = len(det.verts)
        for s in SIDES:
            parts.snow((s * 0.15, -0.285, 0.366), 0.064)
        fit_applique(shell, det, start, "snow")


def hem_radius(z):
    t = max(0, min(1, (0.545 - z) / 0.302))
    return 0.153 + 0.215 * (sin(1.33 * t) ** 0.88)


# Each cut has a different distribution of gathers. Distances are Blender units
# in bind pose, not percentages of radius (the waist is much narrower).
class Cut(NamedTuple):
    gathers: int
    depth: float
    lift: float
    fullness: float
    width: float
    curl: float


CUTS = {
    "bell": Cut(10, 0.029, 0.0035, 0.76, 0.354, 0.010),
    "piping": Cut(12, 0.026, 0.003, 0.43, 0.355, 0.008),
    "sport": Cut(16, 0.02, 0.002, 0.14, 0.347, 0.005),
    "split": Cut(9, 0.023, 0.002, 0.55, 0.359, 0.008),
    "petal": Cut(9, 0.03, 0.007, 0.77, 0.361, 0.014),
    "scallop": Cut(10, 0.029, 0.005, 0.70, 0.359, 0.012),
    "double": Cut(11, 0.023, 0.005, 0.63, 0.363, 0.014),
    "lace": Cut(10, 0.022, 0.004, 0.61, 0.358, 0.011),
    "petals": Cut(9, 0.02, 0.006, 0.58, 0.363, 0.013),
    "coat": Cut(10, 0.028, 0.003, 0.73, 0.363, 0.013),
    "fur": Cut(10, 0.033, 0.004, 0.72, 0.365, 0.014),
}


def fold(cut, a, t, tier):
    """Follow a gathered seam down the grain, releasing narrow tucks into wider flutes."""
    # Ease out at the hem so that the lining and the turned lip meet the
    # outer surface with the same tangent. Keep the front motif on a crest.
    u = t * (2 - t)
    amount = 0.25 if cut.gathers == 16 else 1
    phase = cut.gathers * a + tier * 1.08
    phase += amount * (
        0.38 * sin(3 * a)
        - 0.24 * sin(5 * a)
        + 0.26 * sin(2 * a + 0.5) * u
        + 0.61 * sin(2 * a - 0.35) * sin(pi * t)
        - 0.17 * sin(a * 4) * t
    )
    fullness = 1 + amount * (0.18 * cos(3 * a + 0.4) - 0.11 * cos(5 * a - 0.2) - 0.08 * sin(7 * a))
    # Pinch alternate valleys close to the waistband, flatten and round the
    # front of each hanging panel. The material below the seam rotates gently.
    ridge = cos(phase)
    shape = 0.96 * ridge - (0.17 - 0.075 * u) * cos(phase * 2) + 0.045 * cos(phase * 3)
    if cut.gathers == 16:
        shape += 0.19 * sin(phase * 2)
    else:
        shape -= 0.42 * (1 - u) * cos(phase * 2 + 0.8 * sin(3 * a))
    amp = min(1, t * 7) ** 0.85 * (0.29 + 0.71 * u) * (1 + 0.13 * sin(pi * t))
    delta = cut.depth * amp * fullness * shape
    lift = cut.lift * (1 - ridge) * 0.88 * fullness + 0.0025 * amount * sin(3 * a + 0.45)
    return delta, lift * u * u


def drape(parts):
    """Loft the shell and its returned hem together, with no stacked coincident panels."""
    look = parts.look
    style = look.skirt
    cut = CUTS[style]
    # Heavy velvet drapes in broad arcs. Fine silks flow in softer, longer lines.
    if style in ("bell", "scallop", "double"):
        if look.surface == "velvet":
            cut = cut._replace(gathers=cut.gathers-1, fullness=cut.fullness+.065)
        elif look.surface in ("silk", "satin"):
            cut = cut._replace(gathers=cut.gathers+1, depth=cut.depth*.92)
        elif look.surface == "denim":
            cut = cut._replace(depth=cut.depth*.78, fullness=cut.fullness*.72)
    petal = style in ("petal", "petals") or look.id in (
        "sunflower", "pine_velvet", "gown_ruby_star", "camellia",
        "rose_velvet", "gown_glacier_queen", "festival_lantern", "mint_bow",
    )
    if petal:
        cut = cut._replace(gathers=10, lift=.021, depth=.029, fullness=.85)
    lined = style in ("lace", "scallop", "petals") or look.id in (
        "pine_velvet",
        "lolita_cherry_heart",
        "pinafore_rose_milk",
    )
    tiers = {"double": 2, "lace": 2, "petals": 3}.get(style, 1)
    if look.id in ("sunflower", "camellia", "rose_velvet", "gown_glacier_queen"):
        # Keep the lining behind the scallops at the side of the turn.
        lined = False
    waist = 0.546
    for j in range(tiers):
        # Lower petticoats start under the flounce above. Only the outermost
        # layer reaches the waistband. This keeps the waist a single surface.
        total = (0.313 if style != "sport" else 0.296) - (j * 0.092 if tiers == 3 else j * 0.122)
        edge = waist - total
        r = cut.width - ((0.036 * j + 0.011 * j * (j - 1)) if tiers == 3 else 0.047 * j)
        if petal and tiers > 1:
            r += .014*j
        n = 144 if style in ("sport", "lace") else 108
        roll = cut.curl
        # Distance to cut edge, radial offset on the return, relative fold depth.
        rows = [
            (0.041, -0.068, 0.55),
            (0.004, -0.029, 0.80),
            (-0.004, -0.012, 0.92),
            (-0.002, -0.003, 0.98),
            (0.006, 0.001, 1),
            (0.017, 0, 1),
        ]
        high = 0.124 if tiers == 3 else 0.16
        if j < tiers - 1:
            steps = (0.031, 0.054, 0.082, 0.110, high)
        else:
            steps = [total * f for f in (0.15, 0.24, 0.36, 0.49, 0.62, 0.74, 0.84, 0.92, 0.97, 1)]
        rows.extend((h, 0, 1) for h in steps if h > 0.018)

        def panel(rows, band=False):
            points = []
            for h, offset, k in rows:
                t = min(1, max(0, 1 - max(0, h - 0.009) / (total - 0.009)))
                f = t + cut.fullness * (sin(t * pi * 0.5) ** 0.92 - t)
                radius = 0.153 + (r - 0.153) * f + offset
                if j < tiers - 1:
                    # Continue underneath the tier. Ease the radius inward at the hidden join.
                    radius -= 0.047 * max(0, (h - 0.078) / (high - 0.078)) ** 2
                ring_pts = []
                for i in range(n):
                    a = -pi + i * 2 * pi / n
                    delta, lift = fold(cut, a, t, j)
                    radial = radius + k * delta
                    if petal:
                        # Round each leaf under itself, not just a coloured stripe at the edge.
                        radial -= .017 * max(0, 1-max(0,h)/.042)**2
                        lift *= .92

                    z = edge + h + lift
                    if band and style == "lace":
                        z -= 0.0065 * cos(24 * a) * max(0, min(1, (0.021 - h) / 0.024))
                    ring_pts.append((radial * sin(a), -0.04 - 0.83 * radial * cos(a), z))
                points.append(ring_pts)
            return points

        cloth, surface = look.cloth, look.surface
        if j < tiers - 1 and look.id in (
            "mint_bow",
            "sunflower",
            "gown_glacier_queen",
        ):
            cloth, surface = look.trim, "cotton"
        elif style == "petals":
            # Alternate bodice shade and lining to retain tier separation on ivory.
            if j == 1 or (j == 0 and look.id == "gown_ivory_angel"):
                cloth, surface = look.trim, "satin"
        if look.id in ("gown_sakura_ball", "sakura_bloom", "gown_peach_blossom"):
            cloth, surface = boutique.tint(look.cloth, j*.10), "felt"
        if style in ("piping", "sport") and surface != "dots":
            surface = (
                "pinstripe"
                if look.id in ("black_ribbon","pinafore_navy_school","tennis_navy_star")
                else ("green" if look.id == "tennis_lemon_spark" else "binding")
            )
        # Carry the unstretched hem coordinate through the temporary V channel
        # so piping follows the cloth, even through a turn.
        r2._add_revolved_tube(
            parts.bm,
            panel(rows),
            parts.patch(cloth, surface, "panel"),
            VF,
            ring_vs=[edge + row[0] for row in rows],
        )
        if lined:
            thick = 0.030 if style == "lace" else 0.013 if style == "petals" else 0.019
            # A shallow turned edge; only the facing and the lip protrude.
            band = [
                (0.012, -0.028, 0.85),
                (-0.006, -0.025, 0.90),
                (-roll, -0.012, 0.97),
                (-roll * 0.8, 0.000, 1),
                (-0.003, 0.005, 1),
                (0.007, 0.007, 1),
                (thick * 0.91, 0.006, 1),
                (thick, 0.003, 1),
                (thick - 0.001, -0.009, 1),
            ]
            surface = "eyelet" if style == "lace" else "lace" if style == "petals" else "satin"
            r2._add_revolved_tube(parts.bm, panel(band, True), parts.patch(look.trim, surface), VT)


def skirt(bm, parts):
    look = parts.look
    drape(parts)
    if look.skirt == "split":
        # Sample the finished shell for the two seams. They cannot float
        # when the number of gathers or the shape of the bell changes.
        shell = BVHTree.FromBMesh(parts.bm)
        for side in SIDES:
            pts = []
            for k in range(44):
                t = k / 43
                a = side * (0.80 * t * t + 0.05 * t)
                z = 0.535 - 0.287 * sin(pi * 0.5 * t)
                ray = V((sin(a), -0.83 * cos(a), 0)).normalized()
                hit = shell.ray_cast(V((0, -0.04, z)) + ray, -ray)[0]
                if hit is not None:
                    pts.append(hit + ray * 0.003)
            parts.cord(pts, 0.0075, look.trim)
    sash = look.ribbon if look.top == "pearl" and look.motif == "waist" else look.cloth
    r2.build_waist_sash(
        bm,
        z_mid=0.542,
        half_h=0.018,
        rx=0.167,
        ry=0.135,
        ns=18,
        uv_rect=parts.patch(sash, "satin"),
        vcol=VF,
    )


class Sleeve(NamedTuple):
    end: float  # distance along the hero's Bezier arm
    crown: float  # upper shoulder radius
    ease: float  # fullness just above the cuff
    opening: float
    band: float
    gathers: float
    scoop: float  # raised outside edge of a cap sleeve


CAP = Sleeve(0.577, 0.062, 0.056, 0.049, 0.026, 0.0025, 0.060)
SET_IN = Sleeve(0.644, 0.064, 0.058, 0.052, 0.028, 0.0015, 0.012)
BLOUSE = Sleeve(0.617, 0.066, 0.067, 0.047, 0.033, 0.007, 0.012)
GATHERED = Sleeve(0.642, 0.070, 0.073, 0.048, 0.042, 0.012, 0.010)
JERSEY = Sleeve(0.660, 0.058, 0.054, 0.052, 0.039, 0, 0.006)


def sleeve(bm, parts, side):
    """Loft a sewn sleeve on the same axis and cut plane as the split hero arm."""
    look = parts.look
    citrus = look.id == "lemon_print"
    gathered = citrus or look.skirt in boutique.CUTS
    if gathered:
        cut = Sleeve(.655, .078, .089, .054, .067, .024, .018)
    elif look.top == "pearl":
        cut = CAP
    elif look.top in ("lace", "puff"):
        cut = GATHERED
    elif look.top in ("bib", "round"):
        cut = BLOUSE
    elif look.top in ("sailor", "polo"):
        cut = JERSEY
    else:
        cut = SET_IN

    # Return the lip inside the forearm. The visible skin starts at t=.42,
    # so the shortest edge still overlaps it during a wave.
    end, cuff = cut.end, cut.opening
    seam = end - cut.band
    rows = [
        # t, radius, release of gathers, edge shaping
        (end - 0.092, 0.028, 0, 0.6),
        (end - 0.012, 0.0375, 0, 1),
        (end + 0.004, cuff - 0.003, 0, 1),
        (end, cuff + 0.002, 0, 1),
        (seam, cuff + 0.002, 0, 1),
        (seam - 0.005, cuff - 0.001, 0.08, 0.95),
        (seam - 0.057, cut.ease, 1, 0.72),
        (0.404, (cut.ease + cut.crown) * 0.51, 0.65, 0.32),
        (0.285, cut.crown, 0.16, 0),
        (0.145, cut.crown * 0.89, 0.05, 0),
        (0.015, 0.022, 0, 0),
    ]
    p0 = V((side * 0.088, -0.038, 0.760))
    p1 = V((side * 0.195, -0.018, 0.678))
    p2 = V((side * 0.322, -0.024, 0.524))
    if gathered:
        # A round puff and deep pin tucks eased into a fitted turned cuff.
        rows[5:10] = [
            (seam - .012, cuff - .002, .25, .95),
            (seam - .036, .071, 1, .68),
            (.47, .086, .8, .47),
            (.36, .092, .48, .22),
            (.245, .081, .20, .05),
            (.139, .067, .03, 0),
        ]
    ns = 16 if look.skirt in boutique.CUTS else (20 if cut.gathers >= 0.005 else 14)
    rings = []
    for t, radius, fold_strength, edge in rows:
        ring = []
        for j in range(ns):
            a = 2 * pi * j / ns
            # Shorter outside the arm, longer under it. A small curved
            # front edge on the pearl dresses follows the bound neckline.
            u = t - edge * cut.scoop * (sin(a) - 0.32 * cos(2 * a + 0.4))
            c = p0 * (1 - u) ** 2 + p1 * (2 * u * (1 - u)) + p2 * u**2
            # Bury the root under the sloping shoulder. The top of the cap
            # needs a continuous curve into the neckline, even from behind.
            c.z -= 0.009 * max(0, 1 - t / 0.215)
            axis = ((p1 - p0) * (1 - u) + (p2 - p1) * u).normalized()
            front = axis.cross(V((0, 0, 1))).normalized() * side
            outer = front.cross(axis) * side
            # Ease into the cuff on the visible half. Leave the underarm
            # flatter to keep the crease at the bodice shallow.
            phase = 6 * a + 0.28 * sin(3 * a) + (t - 0.5) * 2 + 0.22
            if gathered:
                phase = 5 * a - .55 + .9 * (t - .5)
            ripple = fold_strength * cut.gathers * (0.86 * cos(phase) - 0.14 * cos(2 * phase))
            r = radius + ripple * (0.88 + 0.12 * sin(a))
            height = r - max(0, r - 0.052) * 0.53 * max(0, -sin(a))
            ring.append(c + front * (r * cos(a)) + outer * (height * sin(a)))
        rings.append(ring)

    cloth, kind = (look.trim, "cotton") if look.top == "bib" else (look.cloth, look.surface)
    start = len(bm.faces)
    panel = parts.patch(cloth, kind, "sleeve")
    r2._add_revolved_tube(bm, rings, panel, VF, flip_normal=side < 0)
    # Keep the cuff welded to the body. Mark the folded binding per face
    # before subdivision so its seam stays clean across checked fabrics.
    edge, thread = boutique.cuff(look) if look.skirt in boutique.CUTS else (look.trim, look.ribbon)
    binding = parts.patch(edge, look.surface if citrus else "cotton", "sleeve")
    if gathered:
        piping = parts.patch(thread, "satin", "sleeve")
    uv = bm.loops.layers.uv.active
    bm.faces.ensure_lookup_table()
    for index in range(start, len(bm.faces)):
        island = binding if index < start + 4 * ns else panel
        if gathered and (index - start) // ns == 4:
            island = piping
        for loop in bm.faces[index].loops:
            # Keep the sample inside the island after Catmull-Clark
            # interpolation; its integer boundary may round down by one.
            loop[uv].uv.x = island[0] + 0.125


def upper(bm, parts):
    look = parts.look
    top = look.top
    bib = top == "bib"
    tank = top == "tank"
    r2.build_bodice_mesh(bm, sleeveless=tank, v_neck=top == "sailor", ns=18, vcol=VT if bib else VF)
    if not tank:
        for s in SIDES:
            if top == "sport":
                r2.build_puff_sleeve(bm, s, fitted=True, ns=14)
            else:
                sleeve(bm, parts, s)
    if bib:
        # The blouse has an elliptical back. Pull the bottom of each strap
        # under the waist seam and keep a stitched edge on both straps.
        boutique.straps(parts, look.cloth, .641)
        patch = []
        for j in range(7):
            t = j/6
            z = .537+.132*t
            patch.append([((.168-.011*t)*sin(i*.067), -.048-(.139-.012*t)*cos(i*.067), z)
                          for i in range(-10,11)])
        r2._add_revolved_tube(parts.bm, patch, parts.patch(look.cloth,look.surface), VF, closed_u=False)
        for s in SIDES:
            parts.bead((s*.081,-.171,.65),.022,look.ribbon if look.motif=="cat" else GOLD)
        if look.id == "cream_cat":
            boutique.bow(parts,.714,.39,"E47548")
        if look.surface == "denim":
            for j in range(-4,5):
                parts.oval((j*.014,-.179+j*j*.00067,.651),(.0048,.004,.0025),CREAM,n=6)
        return
    if top == "mandarin":
        w.stand_collar(bm, r2.UV_COLLAR, VT, ns=20)
        pts = [
            (-0.134, -0.127, 0.598),
            (-0.116, -0.15, 0.642),
            (-0.084, -0.166, 0.69),
            (-0.045, -0.179, 0.72),
            (0, -0.166, 0.745),
            (0.046, -0.142, 0.773),
            (0.059, -0.103, 0.80),
        ]
        parts.cord(pts, 0.009, look.trim)
        for x, z in ((-0.059, 0.714), (-0.11, 0.654)):
            for s in SIDES:
                parts.oval(
                    (x + s * 0.017, -0.174 if z > 0.7 else -0.149, z), (0.026, 0.014, 0.012), look.trim, s * 0.18
                )
        return
    if top in ("sailor", "polo", "round"):
        boutique.collar(parts)
        if look.id == "tennis_matcha_leaf":
            for h in (.665,.602):
                parts.bead((0,-.171,h),.019,CREAM)
        return
    if top in ("piped", "pearl", "tank"):
        pts = w.ellipse_loop(0.09, 0.086, 0.789, 36, cy=-0.04)
        for pt in pts:
            pt.z -= max(0, -pt.y - 0.045) * 0.38
        w.add_closed_tube_loop(parts.bm, pts, lambda _: 0.014 if top != "pearl" else 0.009, r2.UV_COLLAR, VT, 8)
        if top == "pearl":
            for pt in pts[10:27:2]:
                parts.bead(pt, 0.023, CREAM, "satin", 9)
    elif top in ("lapel", "cross"):
        for s in SIDES:
            parts.oval((s * 0.05, -0.147, 0.704), (0.046, 0.026, 0.126), look.trim, s * 0.82, n=14)
    else:
        collar = "sailor" if top in ("sailor", "sport") else ("lolita" if top == "lace" else "peterpan")
        r2.build_collar(bm, style=collar, sleeveless=False, ns=32)
        if top in ("sailor", "sport"):
            w.sailor_collar_stripe(bm, 0.32, 0.44, ns=32)
        if top == "lace":
            for j in range(-6, 7):
                a = j * 0.192
                parts.bead(
                    (0.147 * sin(a), -0.04 - 0.14 * cos(a), 0.752 - 0.024 * cos(a)), 0.018, look.trim, "lace", 8
                )


def pocket(p, x, y, z, w, h, color):
    # Turned top edge and raised topstitch on a rounded patch. fit_applique
    # bends both the pocket and its contents around the same pleats.
    p.oval((x,y,z),(w,.034,h),color,n=20)
    p.cord([(x-w*.92,y-.018,z+h*.49),(x,y-.035,z+h*.5),(x+w*.92,y-.018,z+h*.49)],
           .013,color,"cotton")
    for i in range(-8,9):
        a=i*pi/15
        p.oval((x+w*.89*sin(a),y-.019,z-h*.87*cos(a)),(.009,.005,.0038),CREAM,-a,n=6)


def badge(p):
    look = p.look
    m = look.motif
    c = look.ribbon
    z = 0.626 if look.top == "bib" else 0.681
    y = -0.168 if look.top != "bib" else -0.188
    pos = (0, y, z)
    if m == "chrysanthemum":
        for i in range(3):
            p.flower((0,-.193-.016*i,.617),.102-i*.026,("FFAA15","FFCB23","FF9C15")[i],10-i*2, "E0740E")
        for s in SIDES:
            p.oval((s*.088,-.182,.584),(.055,.015,.026),GREEN,-s*.43)
        return
    if m in ("plain", "v", "frog"):
        return
    if m in ("bow", "school"):
        scale = .67 if m == "school" else 1.01 if look.id=="black_ribbon" else .87
        # The knot grips the placket, while the two loose ends stay free.
        p.oval((0,-.175,.666),(.037,.033,.034),c,surface="felt")
        boutique.bow(p, .66, scale, c)
        if m == "school":
            for s in SIDES:
                p.bead((s*.101,-.162,.552),.018)
    elif m == "lacing":
        p.oval((0,-.168,.658),(.063,.017,.119),CREAM, n=16)
        for s in SIDES:
            for j in range(3):
                p.cord([(s*.037,-.185,.73-j*.046),(-s*.037,-.187,.684-j*.046)],.006,look.cloth)
        p.bow((0,-.207,.553),.65,c)

    elif m == "waist":
        p.bow((0, -0.185, 0.562), 1.08)
    elif m == "buttons":
        for h in (0.665, 0.602):
            p.bead((0, -0.168, h), 0.021, c)
    elif m == "brass":
        for s in SIDES:
            for h in (0.635, 0.58):
                p.bead((s * 0.052, -0.175, h), 0.019)
    elif m in ("strawberry", "apple", "peach", "fruitpocket"):
        kind = m if m != "fruitpocket" else ("peach" if "coral" in look.id else "strawberry")
        if m == "fruitpocket" or m == "apple":
            if m=="apple" or kind=="peach":
                patch=boutique.tint(look.cloth,-.13)
                pocket(p,0,-.331,.398,.129,.108,patch)
                p.fruit((0,-.379,.392),.074,kind)
            else:
                p.fruit((0,-.331,.402),.09,kind)
        else:
            p.fruit((0, -0.189, 0.628), 0.079, kind)
    elif m == "blueberry":
        for x, h in ((-0.043, 0.648), (0.045, 0.655), (0.006, 0.588)):
            p.bead((x, -0.187, h), 0.052, c, "velvet")
            p.bead((x, -0.229, h + 0.008), 0.018, "263570")
        p.oval((0.044, -0.193, 0.724), (0.058, 0.016, 0.026), GREEN, -0.44)
    elif m in ("rose", "sunflower", "sakura", "daisy", "camellia", "sun"):
        sunflower = m in ("sunflower", "sun")
        p.flower(
            (0, -.205 if m == "daisy" else -.18, .595 if m == "daisy" else .614),
            .083 if m == "daisy" else .092,
            c,
            10 if sunflower else 5,
            "864519" if m == "sunflower" else GOLD,
            m in ("rose", "camellia", "sunflower"),
        )
        if m == "rose":
            for i in range(8):
                a=i*2.40
                r=.049-i*.0048
                p.oval((r*sin(a),-.208-i*.003,.622+r*cos(a)),(.048-.002*i,.016,.030-.002*i),
                       ("FF5B76","DC123B","FF4161")[i%3],a+.34,"velvet")
        elif m == "camellia":
            p.flower((0, -.21, .616), .064, "F74647", 5, GOLD)
            for j in range(6):
                p.bead((.022*sin(j*pi/3),-.231,.615+.022*cos(j*pi/3)),.01)
        if m == "sunflower":
            p.bead((0,-.211,.612),.044,"77371B","velvet",16)
            for i in range(12):
                a=i*2.4
                r=.011*sqrt(i)
                p.bead((r*sin(a),-.247+8*r*r,.612+r*cos(a)),.007,"A8591B","felt",6)
    elif m == "leaf":
        p.oval((0.067, -0.182, 0.588), (0.064, 0.016, 0.032), c, -0.73)
    elif m == "star":
        marine = look.top == "sailor"
        p.star((0, -.218 if marine else -.18, .625), .079 if marine else .097, c)
        if look.id == "glacier_gold":
            for s in SIDES:
                for j in range(3):
                    p.oval((s*(.084+.011*j),-.180,.597+.037*j),(.094,.023,.031),
                           ("BBE6FF","D2F0FF","B3E2FF")[j],-s*.38, "felt")
    elif m == "snow":
        p.snow(pos, 0.096)
    elif m == "moon":
        pts = [
            (0.012 + 0.056 * cos(a), -0.165, 0.682 + 0.056 * sin(a))
            for a in [1.02 + k * 0.204 for k in range(22)]
        ]
        p.cord(pts, lambda t: 0.002 + 0.022 * sin(t * pi), GOLD, "metal", 9)
        if look.id != "lolita_moon_pearl":
            p.bow((0, -0.187, 0.545), 1, c if look.id != "night_gown" else CREAM)
    elif m == "wisteria":
        for j, (x, h) in enumerate(
            (
                (0.075, 0.72),
                (0.032, 0.657),
                (0.084, 0.602),
                (0.027, 0.542),
                (0.069, 0.477),
                (0.084, 0.415),
                (0.076, 0.359),
            )
        ):
            r = 0.050 - j * 0.0035
            depth = -0.161 if h > 0.532 else -0.067 - 0.83 * hem_radius(h)
            p.flower((x, depth, h), r, c if j % 2 == 0 else "E091EF", leaves=j in (0, 2, 4))
    elif m in ("heart", "gem"):
        if m == "heart":
            for s in SIDES:
                p.oval((s * 0.035, y, 0.634), (0.048, 0.028, 0.075), GOLD, s * 0.63)
                p.oval((s * 0.03, y - 0.012, 0.634), (0.043, 0.027, 0.067), c, s * 0.63, "satin")
        else:
            pos=(0,-.194,.634)
            y,z=pos[1:]
            p.oval(pos, (0.066, 0.032, 0.081), GOLD, surface="metal", n=14)
            p.oval((0, y - 0.017, z), (0.051, 0.035, 0.064), c, surface="metal", n=10)
    elif m == "tie":
        for s in SIDES:
            p.oval((s * 0.03, -0.184, 0.642), (0.024, 0.019, 0.07), c, -s * 0.35)
        p.bead(pos, 0.031, c, "satin")
    elif m == "butterfly":
        for s in SIDES:
            for j in SIDES:
                x=s*(.073 if j>0 else .057)
                h=.627+.044*j
                angle=s*j*.89
                p.oval((x,-.199,h),(.055,.028,.091 if j>0 else .071),"2564BC",angle,"felt",n=16)
                p.oval((x,-.217,h),(.038,.021,.070 if j>0 else .049),c,angle,"satin",n=14)
                p.bead((x,-.233,h),.016,CREAM)
            p.cord([(0,-.214,.657),(s*.016,-.207,.716),(s*.048,-.202,.731)],.005,GOLD)
        p.oval((0,-.229,.623),(.021,.024,.069),CREAM,n=14)
        p.bead((0,-.224,.682),.018)
    elif m == "candy":
        for s in SIDES:
            for j in SIDES:
                p.oval((s*.096,-.181,.579+.017*j),(.052,.024,.021),BLUSH,s*j*-.38)
        p.oval((0,-.2,.579),(.079,.043,.067),"FA3D6E",n=18)
        for j in range(5):
            pts=[]
            for i in range(12):
                t=i/11
                angle=j*2*pi/5 + .96*t
                pts.append((.072*t*sin(angle),-.243+.027*t*t,.579+.061*t*cos(angle)))
            p.cord(pts,lambda t:.003+.012*t,"FFF0E1")
    elif m in ("cloud", "bee"):
        p.bow((0, -0.202, 0.567), 0.92)
        if m == "bee":
            for s in SIDES:
                p.oval((s * 0.041, y, 0.703), (0.042, 0.014, 0.028), CREAM, -s * 0.4)
            p.bead(pos, 0.042, "68381E")
            for h in (0.668, 0.697):
                p.oval((0, -0.222, h), (0.043, 0.018, 0.011), GOLD)
        else:
            for s in SIDES:
                p.bead((s * 0.042, y, 0.65), 0.035, CREAM, "fur")
            p.bead((0, y - 0.008, 0.663), 0.047, CREAM, "felt")
    elif m == "cherry":
        for s in SIDES:
            p.bead((s * 0.046, -0.203, 0.564), 0.046, "D41F26", "satin")
            p.oval((s * 0.032, -0.19, 0.626), (0.048, 0.014, 0.02), GREEN, s * 0.38)
    elif m == "pockets":
        for s in SIDES:
            pocket(p,.152*s,-.316,.385,.087,.082,"EE9615")
        p.oval((.152,-.353,.397),(.071,.018,.057),CREAM)
        p.oval((.152,-.364,.397),(.061,.017,.048),"FFB514")
        for j in range(3):
            p.oval((.152,-.382,.397),(.054,.004,.004),CREAM,j*pi/3,n=8)
        p.oval((.183,-.353,.464),(.043,.014,.019),GREEN,-.5)
    elif m == "apron":
        p.oval((0,-.316,.412),(.227,.027,.135),look.trim,n=26)
        for j in range(-11,12):
            a=j*pi/18
            p.bead((.216*sin(a),-.317,.416-.132*cos(a)),.024,CREAM,"lace",8)
            p.bead((.216*sin(a),-.337,.416-.132*cos(a)),.006,c,"cotton",6)
    elif m == "pocket":
        pocket(p,0,-.316,.387,.129,.094,boutique.tint(look.cloth,-.11))
    elif m in ("latte", "cat"):
        z = 0.391
        p.oval(
            (0, -0.316, z),
            (0.132, 0.038, 0.092),
            c,
            n=20,
        )
        if m == "latte":
            p.oval((0, -0.35, z + 0.047), (0.10, 0.022, 0.05), CREAM)
            p.oval((0, -0.359, z + 0.047), (0.077, 0.019, 0.033), "734227")
            p.bead((0.11, -0.316, z + 0.02), 0.032, CREAM)
            for sign in SIDES:
                p.oval((sign * 0.013, -0.385, z + 0.043), (0.015, 0.008, 0.029), CREAM, sign * 0.59)
        if m == "cat":
            for s in SIDES:
                p.oval((s * 0.07, -0.34, z + 0.083), (0.039, 0.021, 0.047), c, -s * 0.34)
                p.bead((s * 0.044, -0.364, z + 0.002), 0.013, "582F43")
                p.oval((s * 0.079, -0.36, z - 0.022), (0.023, 0.009, 0.009), BLUSH)
                for h in (-0.028, -0.008):
                    p.oval((s * 0.087, -0.355, z + h), (0.019, 0.007, 0.004), "763B51", -s * 0.24, n=7)
                p.oval((s * 0.07, -0.356, z + 0.081), (0.023, 0.012, 0.029), "F695B6", -s * 0.34, n=8)
            p.bead((0, -0.369, z - 0.014), 0.012, "753B4D")

    elif m == "pearls":
        for i in range(-5, 6):
            a = i * 0.221
            p.bead((0.176 * sin(a), -0.044 - 0.15 * cos(a), 0.546), 0.019, CREAM)
    else:
        raise ValueError(m)


def hem_detail(p):
    detail = p.look.hem
    if detail == "-":
        return
    if detail in ("seeds", "pearls"):
        # Attach to the actual pleat, including curvature and the turned hem.
        tree = BVHTree.FromBMesh(p.bm)
        levels = (0.307, 0.394, 0.464) if detail == "seeds" else (0.319,)
        for j, h in enumerate(levels):
            for k in range(12):
                a = k * pi / 6 + (pi / 12 if j == 1 else 0)
                ray = V((sin(a), -0.83 * cos(a), 0)).normalized()
                hit, normal, _, _ = tree.ray_cast(V((0, -0.04, h)) + ray, -ray)
                if hit is not None:
                    p.bead(hit + 0.002 * normal, 0.014 if detail == "seeds" else 0.024, CREAM, "satin", 9)
        return
    if detail == "roses":
        for s in SIDES:
            for x,z in ((.135,.44),(.192,.314)):
                p.flower((s*x,-.307,z),.051,"DF3F5C",leaves=True)
                p.flower((s*x,-.325,z),.032,"AA0E36",center="FF8089")
        return
    if detail == "fan":
        for j in range(-5,6):
            angle=j*.208
            p.oval((.098*sin(angle),-.309,.292+.097*cos(angle)),(.024,.014,.103),
                   "FFEAD6" if j%2 else "FFD0B6",angle,n=9)
            p.cord([(0,-.331,.294),(.151*sin(angle),-.331,.294+.151*cos(angle))],.004,"CD7344")
            if j%2:
                p.flower((.159*sin(angle),-.337,.294+.159*cos(angle)),.025,"F25B7D")
        p.bead((0,-.346,.294),.018,GOLD)
        return
    if detail in (
        "gold",
        "porcelain",
        "lilac",
        "sakura",
        "lotus",
        "clouds",
        "lantern",
        "leaves",
        "scroll",
    ):
        for s in SIDES:
            x = s * 0.17
            if detail == "clouds":
                for i in (-1,0,1):
                    p.oval((x+.062*i,-.306,.33+.032*(1-abs(i))),(.054,.021,.057),CREAM,n=12)
                p.oval((x,-.309,.315),(.089,.019,.032),CREAM)
                spiral=[]
                for j in range(21):
                    t=j/20
                    spiral.append((x+s*.065*t*cos(t*7.5),-.33,.339+.033*t*sin(t*7.5)))
                p.cord(spiral,.006,"B85139")
            elif detail == "scroll":
                pts = []
                for j in range(25):
                    t = j / 24
                    pts.append(
                        (
                            x + s * 0.057 * t * cos(t * 8),
                            -0.309 + 0.018 * t * cos(t * 8),
                            0.333 + 0.054 * t * sin(t * 8),
                        )
                    )
                p.cord(pts, .008, p.look.trim)
            elif detail == "lantern":
                p.oval((x,-.31,.406),(.06,.027,.061),"CE2032",n=14)
                for j in (-1,0,1):
                    p.oval((x+.026*j,-.328,.406),(.019,.014,.052),"EF2630",n=10)
                    p.cord([(x+.009*j,-.31,.355),(x+.013*j,-.312,.277)],.006,"BD241D")
                for h in (.354,.46):
                    p.oval((x,-.323,h),(.039,.019,.012),GOLD)
                p.cord([(x,-.31,.464),(x,-.31,.502)],.006,"AD3A13")
            elif detail == "leaves":
                for k in SIDES:
                    p.oval((x + k * 0.025, -0.298, 0.352), (0.023, 0.013, 0.067), CREAM, k * 0.54)
            elif detail == "lotus":
                for k in range(-2, 3):
                    p.oval(
                        (x + 0.048 * sin(k * 0.6), -0.303, 0.362 + 0.048 * cos(k * 0.6)),
                        (0.026, 0.018, 0.062),
                        BLUSH,
                        k * 0.67,
                    )
                p.oval((x, -0.332, 0.313), (0.085, 0.017, 0.024), GREEN, -0.21 * s)
            else:
                color = {"porcelain": CREAM, "gold": GOLD, "lilac": "EDB3F7", "sakura": "FF9C95"}[detail]
                p.flower((x, -0.293, 0.356), 0.064, color, leaves=detail != "gold")
                p.flower((s * 0.103, -0.253, 0.451), 0.041, color, leaves=detail != "gold")
        return
    for i in range(-1, 2):
        x = i * 0.176
        y = -0.318 if i else -0.366
        pos = (x, y, 0.33)
        if detail == "stars":
            p.star(pos, 0.049 if i else 0.065, p.look.ribbon)
        elif detail == "lemon":
            if p.look.motif == "pockets":
                return
            if p.look.motif == "pocket" and i <= 0:
                continue
            p.fruit(pos, 0.058, "lemon")
        elif detail == "bows":
            p.bow(pos, 0.46, CREAM)
        elif detail == "orange":
            p.oval(pos, (0.065, 0.023, 0.065), CREAM, n=14)
            p.oval((x, y - 0.01, 0.33), (0.057, 0.022, 0.057), "FF9422", n=14)
            for k in range(4):
                p.oval((x, y - 0.03, 0.33), (0.058, 0.005, 0.005), CREAM, k * pi / 4, n=7)
        elif detail == "brass":
            return
        else:
            raise ValueError(detail)


def fit_applique(shell, det, start, kind):
    det.verts.ensure_lookup_table()
    # Bias toward the outer envelope so lettering and flowers bridge the valleys.
    for v in list(det.verts)[start:]:
        x, y, z = v.co
        if z > 0.534:
            continue
        depths = []
        for offset in (-0.026, 0, 0.026):
            hit, _, _, _ = shell.ray_cast(V((x + offset, -1, z)), V((0, 1, 0)))
            if hit is not None:
                depths.append(hit.y)
        if not depths:
            continue
        if kind == "wisteria":
            base = -0.067 - 0.83 * hem_radius(z)
        elif kind in ("pocket", "pockets", "latte", "cat", "apron"):
            base = -0.316
        elif kind in ("apple", "fruitpocket"):
            base = -0.331
        elif kind in ("orange", "bows", "stars", "lemon"):
            base = -0.366 if abs(x) < 0.096 else -0.318
        elif kind == "snow":
            base = -0.285
        elif kind in ("gold", "porcelain", "lilac", "sakura"):
            base = -0.253 if z > 0.417 else -0.293
        else:
            base = -0.307
        depth = min(depths) * 0.65 + sum(depths) / len(depths) * 0.35
        # The backing follows the slope up towards the narrow waist. Keep the
        # relief above it independent, so a turn doesn't expose a floating edge.
        if kind in ("clouds", "fan", "lantern", "cat", "latte", "apple", "pocket", "pockets", "fruitpocket", "apron", "stars", "snow"):
            bend = 0.96 if kind in ("stars", "snow", "lantern", "clouds", "fan") else 0.89
            inset = 0.004
        else:
            bend = 0.56 if kind == "orange" else 0.78
            inset = 0.008
        v.co.y = base + (depth - base) * bend - inset + (y - base) * 0.77


def bake(mesh, parts):
    """Bake contact AO, pleat valleys and authoring swatches to one vertex stream."""
    look = parts.look
    mesh.update()
    tree = BVHTree.FromPolygons([v.co for v in mesh.vertices], [p.vertices[:] for p in mesh.polygons])
    rays = 80
    dirs = [
        V(
            (
                sqrt(1 - (i + 0.5) / rays) * cos(i * 2.39996323),
                sqrt(1 - (i + 0.5) / rays) * sin(i * 2.39996323),
                sqrt((i + 0.5) / rays),
            )
        )
        for i in range(rays)
    ]
    # Gather shading must ignore the silhouette of an applique. Otherwise a
    # pocket or a raised button casts a second, disconnected shadow on its sides.
    source_uv = mesh.uv_layers[0].data
    shell_faces = []
    for face in mesh.polygons:
        index = int(source_uv[face.loop_start].uv.x)-2
        if index>=0 and parts.swatches[index][2]=="panel":
            shell_faces.append(face.vertices[:])
    shell = BVHTree.FromPolygons([v.co for v in mesh.vertices],shell_faces) if shell_faces else tree
    baked = []
    for v in mesh.vertices:
        rot = v.normal.to_track_quat("Z", "Y")
        c = v.co + v.normal * 0.001
        occ = 0
        for d in dirs:
            dist = tree.ray_cast(c, rot @ d, 0.19)[3]
            if dist is not None:
                occ += 1 - dist / 0.19
        x, y, z = v.co
        theta = atan2(.83*x, -y - .04)
        # Only real occlusion darkens a fold; no screen-space or radial painted valleys.
        # A short second bounce from the skirt keeps light tints out of muddy grey.
        ao = max(0.43, 1 - 0.97 * occ / rays)
        if z < 0.538:
            # Light lost between gathered panels. A broad kernel leaves relief
            # on the folds, without stamping a stripe onto beads or lining.
            distance = sqrt(x * x + ((y + 0.04) / 0.83) ** 2)
            shadow = 0.0
            if distance > 0.15:
                for da in (-0.19, 0.19):
                    ray = V((sin(theta + da), -0.83 * cos(theta + da), 0)).normalized()
                    hit = shell.ray_cast(V((0, -0.04, z)) + ray, -ray)[0]
                    if hit is not None:
                        other = sqrt(hit.x**2 + ((hit.y + 0.04) / 0.83) ** 2)
                        shadow += min(0.055, max(0.0, other - distance))
                ao *= 1.0 - 1.88 * shadow
        if look.id == "lemon_print":
            # Pale cotton returns more window light into the gathers and behind the embroidery.
            ao = 1 - (1 - ao) * .63
        elif look.skirt in boutique.CUTS:
            ao = 1 - (1 - ao) * (.74 if look.surface != "velvet" else .84)
        baked.append((theta / (2 * pi) + 0.5, z, ao, x))
    # FBX exports sRGB vertex bytes. UV0 stays in the garment's bind space,
    # UV1 carries surface type + free-end weight, even after CPU skinning.
    mesh.uv_layers.new(name="Fabric")
    uv = mesh.uv_layers[0].data
    params = mesh.uv_layers[1].data
    col = mesh.color_attributes[0].data
    zones = [
        (look.cloth, look.surface, 0),
        (
            look.trim,
            "fur" if look.skirt == "fur" else ("lace" if look.skirt == "lace" else "cotton"),
            0,
        ),
        (look.ribbon, "satin", 0),
    ]
    for face in mesh.polygons:
        cross = max(baked[v][0] for v in face.vertices) - min(baked[v][0] for v in face.vertices) > 0.5
        for k in face.loop_indices:
            u, z, ao, x = baked[mesh.loops[k].vertex_index]
            old = uv[k].uv.x
            if old >= 2:
                color, kind, motion = parts.swatches[int(old) - 2]
            else:
                rgb = col[k].color[:3]
                color, kind, motion = zones[rgb.index(max(rgb))]
            # UV1.y is signed. Negative denotes static matte sleeve fabric,
            # positive values remain the existing free-end swing weights.
            weight = -1 if motion == "sleeve" else 0
            if motion == "drop":
                weight = 1
            if motion == "pin":
                parts.waist_pins.add(mesh.loops[k].vertex_index)
            if motion == "sash":
                weight = .78 * min(1, max(0, (.544 - z) / .135))
            if motion == "loop":
                weight = min(0.42, abs(x) * 3.2)
            if motion == "tail":
                base = 0.733 if look.top == "cape" else (0.55 if look.motif == "waist" else 0.675)
                weight = min(1, max(0, (base - z) / (0.139 if look.top == "cape" else 0.12)))
            if kind == "eyelet" or motion == "panel":
                z = uv[k].uv.y
            uv[k].uv = (u + 1 if cross and u < 0.5 else u, z)
            params[k].uv = (SWATCHES.index(kind), weight)
            col[k].color_srgb = (*(v / 255 for v in bytes.fromhex(color)), ao)


def build(look):
    bpy.ops.wm.read_factory_settings(use_empty=True)

    def make(bm, det):
        nonlocal parts
        parts = Parts(det, look)
        if look.id == "lemon_print":
            from atelier_citrus import sundress
            for side in SIDES:
                sleeve(bm, parts, side)
            sundress(bm, parts)
        elif look.skirt in boutique.CUTS:
            boutique.make(bm, parts, sleeve)
        elif look.top == "cape":
            cape(bm, det, parts)
        else:
            upper(bm, parts)
            skirt(bm, parts)
            # Drape the outer applique around the skirt rather than leaving it
            # in a front-facing plane. Keep its shallow relief and the bow's free ends.
            shell = BVHTree.FromBMesh(det)
            start = len(det.verts)
            badge(parts)
            if look.motif in ("cat", "apple", "fruitpocket", "apron", "pocket", "pockets", "latte", "wisteria"):
                fit_applique(shell, det, start, look.motif)
            if look.motif == "apron":
                # The edge of the apron protrudes beyond the sash. Sew the
                # free ends over the patch instead of through the waistband.
                start = len(det.verts)
                parts.oval((0,-.19,.565),(.04,.05,.032),look.ribbon)
                parts.bow((0, -.218, .566), .92)
                for v in list(det.verts)[start:]:
                    t = min(1, max(0, (.57-v.co.z)/.049))
                    v.co.y -= .031*t
            start = len(det.verts)
            hem_detail(parts)
            if look.hem not in ("-", "seeds", "pearls"):
                fit_applique(shell, det, start, look.hem)
        return 0, 0, ""

    parts = None
    name = "atelier_" + look.id
    w.GEOMETRY[name] = make
    obj, _, _, _ = w.build_dress_object(name, 1)
    bake(obj.data, parts)
    arm = r2.create_standard_hero_armature(RIG)
    r2.assign_dress_rig_weights(obj, arm, RIG)
    if parts.waist_pins:
        pins = sorted(parts.waist_pins)
        for group in obj.vertex_groups:
            group.remove(pins)
        obj.vertex_groups["Pelvis"].add(pins, 1.0, "REPLACE")
    obj.data.calc_loop_triangles()
    root = w.MODELS_DIR if look.id in STARTERS else w.ART / "Dresses" / "Atelier"
    kb = r2.export_rigged_fbx(arm, [obj], root / (name + ".fbx"))
    print("TAILORED", look.id, len(obj.data.loop_triangles), kb, flush=True)


if __name__ == "__main__":
    looks = [
        Look(*line.split())
        for line in (HERE / "atelier.tsv").read_text().splitlines()
        if line.strip() and not line.startswith("#")
    ]
    ids = {s.id for s in looks}
    expected = {
        a.stem for a in w.ITEMS_DIR.glob("*.asset") if a.stem != "mystery" and "  slot: 0\n" in a.read_text()
    }
    if len(ids) != len(looks) or ids != expected:
        raise ValueError(("duplicate / missing recipe", ids ^ expected))
    chosen = set(sys.argv[sys.argv.index("--") + 1 :]) if "--" in sys.argv else ids
    if chosen - ids:
        raise ValueError(chosen - ids)
    for look in looks:
        if look.id in chosen:
            build(look)
