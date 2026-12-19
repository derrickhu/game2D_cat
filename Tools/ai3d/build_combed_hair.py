"""Rebuild Sweetheart curls and jade buns in Blender from the common face.

blender -b --python Tools/ai3d/build_combed_hair.py
Use -- --dest <Heads> for a staging build. UV0 is a dye/ornament atlas,
UV1 stays on the original face, UV2 is added by WardrobeTemplateImporter.
"""

import json
import sys
from math import cos, pi, sin
from pathlib import Path

import bpy
import numpy as np
from mathutils import Vector as V

sys.path.insert(0, str(Path(__file__).resolve().parent))
import graft_heads_faceplate as face  # noqa: E402

COMBED = ("head_twin_tails", "head_oriental_buns")
PINK, FOLD, LIGHT, GOLD, JADE, PEARL, CORAL, HONEY = range(8)
PALETTE = (
    "FD9DAF",
    "DE557B",
    "FFD3D2",
    "FAAE43",
    "5ADAC7",
    "FFF4DD",
    "F27B8B",
    "FFE08C",
)


def atlas(plate, skin):
    # A smooth value gradient along each lock, with quieter fine comb lines.
    # Do not paint light direction into this strip. HairLight follows the head.
    base = np.full((64, 64, 4), (0.83, 0.61, 0.42, 1), dtype=np.float32)
    art, _ = face.compose_atlas(base, plate, skin)
    v, u = np.mgrid[0:640, 0:1024]
    t = (v - 18) / 480
    q = 2 * pi * (u - 32) / 960
    curve = q + 0.038 * np.sin(4 * t + q) + 0.026 * np.cos(8 * t - 2 * q)
    comb = (
        0.039 * np.cos(6 * curve)
        + 0.016 * np.sin(17 * curve + 3 * t)
        + 0.009 * np.sin(51 * curve + 2 * t)
    )
    lum = (
        0.906
        + 1.03 * comb
        - 0.151 * (np.abs(t - 0.55) * 1.95) ** 2
        + 0.031 * np.sin(q * 3 + 4 * t)
    )
    # Soft lowlights follow the strand arc, rather than stretching
    # across the silhouette at a turn.
    lum += 0.019 * np.cos(12 * curve + 2 * t) + 0.011 * np.sin(31 * curve + 4 * t)
    art[384:912, :, :3] = lum[:528, :, None] * np.array([1, 0.785, 0.594])
    art[384:912, :, 3] = 1
    for i, color in enumerate(PALETTE):
        art[912:, 128 * i : 128 * i + 128, :3] = (
            np.frombuffer(bytes.fromhex(color), np.uint8) / 255
        )
        art[912:, 128 * i : 128 * i + 128, 3] = 0
    return art


def loft(rings, swatch=None):
    # Continuous closed cross-sections. Keep UV splits off the front.
    n = len(rings[0])
    v = [tuple(x) for row in rings for x in row]
    polys, uv = [], []

    def add(ids, coords):
        polys.append(ids)
        if swatch is not None:
            uv.append([((swatch + 0.5) / 8, 0.947)] * len(ids))
        else:
            uv.append(
                [
                    (0.03125 + 0.9375 * j / n, 0.86 - 0.466 * i / (len(rings) - 1))
                    for i, j in coords
                ]
            )

    for i in range(len(rings) - 1):
        for j in range(n):
            a = i * n + j
            b = i * n + (j + 1) % n
            add((a, b, b + n, a + n), ((i, j), (i, j + 1), (i + 1, j + 1), (i + 1, j)))
    for i in (0, len(rings) - 1):
        add(tuple(i * n + j for j in range(n)), [(i, j) for j in range(n)])
    return dict(verts=v, faces=polys, uv0=uv, uv2=[[(0, 0)] * len(f) for f in polys])


def curve(points, steps):
    p = [V(x) for x in points]
    out = []
    for j in range(steps + 1):
        k = j * (len(p) - 1) / steps
        i = min(int(k), len(p) - 2)
        a, b, c, d = p[max(0, i - 1)], p[i], p[i + 1], p[min(i + 2, len(p) - 1)]
        t = k - i
        out.append(
            b
            + 0.5
            * t
            * ((c - a) + t * (2 * a - 5 * b + 4 * c - d + t * (3 * (b - c) + d - a)))
        )
    return out


class Coiffure:
    def __init__(self, buns):
        self.parts = []
        self.mobile = []
        self.buns = buns

    def lock(
        self, points, depth=0.70, steps=14, n=10, color=None, axis=(1, 0, 0), twist=0
    ):
        path = curve([p[:3] for p in points], steps)
        widths = curve([(p[3], 0, 0) for p in points], steps)
        rings = []
        last = None
        for i, x in enumerate(path):
            tangent = (path[min(steps, i + 1)] - path[max(0, i - 1)]).normalized()
            if last is None:
                across = (V(axis) - tangent * V(axis).dot(tangent)).normalized()
            else:
                across = last.rotation_difference(tangent) @ across
            last = tangent
            normal = tangent.cross(across)
            t = i / steps
            w = max(0.001, widths[i].x)
            row = []
            for j in range(n):
                a = 2 * pi * j / n + twist * t + pi / 2
                r = (
                    1
                    if color is not None
                    else (1 + 0.026 * sin(3 * a + 0.7 * t) + 0.015 * sin(5 * a - 2 * t))
                )
                row.append(x + w * r * (cos(a) * across + sin(a) * depth * normal))
            rings.append(row)
        self.parts.append(loft(rings, color))

    def gem(self, c, r, col=None, n=9, rows=6, roll=0, twist=0):
        x, y, z = c
        rx, ry, rz = r
        rings = []
        for i in range(rows + 1):
            p = pi * ((i + 0.12) / (rows + 0.24))
            row = []
            for j in range(n):
                a = 2 * pi * j / n + twist * i / rows
                f = 1 + 0.065 * cos(6 * a - 2 * p) * sin(p) if col is None else 1
                u = rx * sin(p) * cos(a) * f
                w = rz * cos(p)
                row.append(
                    (
                        x + u * cos(roll) - w * sin(roll),
                        y + ry * sin(p) * sin(a) * f,
                        z + u * sin(roll) + w * cos(roll),
                    )
                )
            rings.append(row)
        self.parts.append(loft(rings, col))

    def crown(self):
        rings = []
        for i in range(17):
            row = []
            for j in range(48):
                a = 2 * pi * j / 48
                cut = 1.49 + 1.21 * min(1, max(0, (0.84 - cos(a)) * 1.1))
                p = 0.028 + (cut - 0.028) * i / 16
                b = a + 0.19 * cos(p) + 0.08 * sin(3 * a + p)
                f = 1 + (0.018 * cos(12 * b) + 0.008 * sin(19 * b)) * sin(p)
                row.append(
                    (
                        0.305 * sin(a) * sin(p) * f,
                        0.012 - 0.314 * cos(a) * sin(p) * f,
                        1.143 + 0.336 * cos(p) * f,
                    )
                )
            rings.append(row)
        # Close against the inside of the lining, not across the cheeks.
        for f in (0.79, 0.31):
            rings.append(
                [(x * f, y * f, 1.15 + (z - 1.15) * f) for x, y, z in rings[16]]
            )
        self.parts.append(loft(rings))

    def jade_fringe(self):
        # A rounded, double centre fringe. Ease the two outer sections
        # outwards into the temple locks, leaving the eyebrows clear.
        for side in (-1, 1):
            x, w = (-0.021, 0.05) if side < 0 else (0.051, 0.036)
            self.lock(
                [
                    (side * 0.008, -0.041, 1.45, 0.037),
                    (side * 0.019, -0.151, 1.417, 0.057),
                    (side * 0.026, -0.258, 1.327, 0.066),
                    (x * 0.83, -0.312, 1.219, w + 0.013),
                    (x, -0.321, 1.161, w),
                    (x, -0.316, 1.131, w * 0.84),
                    (x, -0.311, 1.121, w * 0.45),
                ],
                0.55, 18, 12,
            )
            self.lock(
                [
                    (side * 0.019, -0.046, 1.446, 0.032),
                    (side * 0.052, -0.156, 1.406, 0.055),
                    (side * 0.087, -0.236, 1.32, 0.071),
                    (side * 0.119, -0.28, 1.215, 0.06),
                    (side * 0.145, -0.268, 1.152, 0.041),
                    (side * 0.177, -0.237, 1.122, 0.012),
                ],
                0.56, 16, 12, axis=(0.92, side * 0.39, 0),
            )
            self.lock(
                [
                    (side * 0.041, -0.054, 1.447, 0.042),
                    (side * 0.109, -0.153, 1.397, 0.059),
                    (side * 0.168, -0.209, 1.282, 0.064),
                    (side * 0.201, -0.222, 1.167, 0.054),
                    (side * 0.214, -0.214, 1.063, 0.039),
                    (side * 0.194, -0.205, 0.966, 0.006),
                ],
                0.68, 16, 12, axis=(0.78, side * 0.63, 0),
            )

    def swept_fringe(self):
        tips = [
            (-0.216, 1.062),
            (-0.181, 1.137),
            (-0.117, 1.081),
            (-0.050, 1.162),
            (0.048, 1.085),
            (0.082, 1.102),
            (0.161, 1.142),
            (0.224, 1.032),
        ]
        part = -0.041
        for i, (tip, length) in enumerate(tips):
            a = (i - 3.5) * 0.249
            path = []
            for j, (r, z, w) in enumerate(
                [
                    (0.043, 1.444, 0.033),
                    (0.148, 1.410, 0.059),
                    (0.248, 1.322, 0.073),
                    (0.299, 1.228, 0.068),
                    (0.308, 1.172, 0.055),
                    (0.307, length + 0.017, 0.023),
                    (0.302, length, 0.002),
                ]
            ):
                t = j / 6
                phase = a - 0.155 * sin(t * pi)
                x = part * (1 - t) ** 1.6 + r * sin(phase)
                delta = tip - 0.302 * sin(a)
                weight = t**3.6
                x += delta * weight
                y = -((max(0.0001, r * r - (x - part * (1 - t) ** 1.6) ** 2)) ** 0.5)
                y -= (0.012 if i in (2, 4, 6) else -0.003) * t**2
                if j == 5:
                    w *= 0.62
                path.append((x, y, z + 0.005 * sin(i * 1.6) * sin(pi * t), w))
            self.lock(path, 0.56, 15, 10, axis=(cos(a), sin(a), 0), twist=0.13)
        self.lock(
            [
                (-0.066, -0.19, 1.37, 0.021),
                (-0.051, -0.289, 1.27, 0.041),
                (-0.021, -0.328, 1.16, 0.033),
                (0.008, -0.327, 1.108, 0.019),
                (0.058, -0.312, 1.077, 0.001),
            ],
            0.46,
            16,
            10,
        )

    def bangs(self):
        if self.buns:
            self.jade_fringe()
        else:
            self.swept_fringe()
        for s in (-1, 1):
            # Face-framing locks turn in under the cheeks.

            def mirror(points):
                return [(s * x, y, z, r) for x, y, z, r in points]

            if self.buns:
                # Separate the inward curl from the short outer layer.
                self.lock(
                    mirror([
                        (0.062, -0.061, 1.436, 0.044),
                        (0.186, -0.17, 1.337, 0.069),
                        (0.235, -0.193, 1.223, 0.061),
                        (0.242, -0.198, 1.062, 0.058),
                        (0.221, -0.193, 0.933, 0.046),
                        (0.194, -0.182, 0.865, 0.029),
                        (0.151, -0.172, 0.823, 0.005),
                    ]),
                    0.87, 19, 12, axis=(0.76, s * 0.65, 0),
                )
                self.lock(
                    mirror([
                        (0.154, -0.037, 1.365, 0.074),
                        (0.251, -0.102, 1.245, 0.079),
                        (0.267, -0.122, 1.087, 0.061),
                        (0.253, -0.125, 0.96, 0.043),
                        (0.244, -0.125, 0.912, 0.029),
                        (0.218, -0.128, 0.875, 0.006),
                    ]),
                    0.88, 16, 10, axis=(0.73, s * 0.68, 0),
                )
                continue

            end = 0.866
            self.lock(
                mirror(
                    [
                        (0.058, -0.044, 1.437, 0.044),
                        (0.178, -0.162, 1.349, 0.068),
                        (0.246, -0.179, 1.224, 0.062),
                        (0.265, -0.166, 1.079, 0.050),
                        (0.234, -0.193, 0.949, 0.065),
                        (0.211, -0.181, end + 0.054, 0.042),
                        (0.166, -0.167, end, 0.002),
                    ]
                ),
                0.80,
                16,
                10,
                axis=(0.64, s * 0.76, 0),
            )
            self.lock(
                mirror(
                    [
                        (0.176, -0.181, 1.305, 0.032),
                        (0.213, -0.219, 1.214, 0.042),
                        (0.222, -0.220, 1.127, 0.041),
                        (0.196, -0.220, 1.016, 0.025),
                        (0.167, -0.217, 0.957, 0.002),
                    ]
                ),
                0.73,
                13,
                10,
                axis=(0.8, s * 0.6, 0),
            )
            self.lock(
                mirror(
                    [
                        (0.154, -0.035, 1.37, 0.07),
                        (0.255, -0.088, 1.25, 0.078),
                        (0.258, -0.109, 1.06, 0.066),
                        (0.214, -0.148, 0.947, 0.066),
                        (0.196, -0.151, 0.887, 0.039),
                        (0.157, -0.138, 0.852, 0.002),
                    ]
                ),
                0.91,
                15,
                10,
                axis=(0.41, s * 0.91, 0),
            )

    def pony(self, s):
        # The hanging lock turns in depth as well as in silhouette. A narrow
        # secondary ribbon tracks the same centreline and peels off at the tip.
        path = [
            (0.235, 0.022, 1.341, 0.059),
            (0.336, 0.037, 1.375, 0.079),
            (0.402, 0.058, 1.327, 0.081),
            (0.410, 0.083, 1.219, 0.086),
            (0.389, 0.035, 1.103, 0.077),
            (0.418, -0.027, 1.016, 0.073),
            (0.414, -0.084, 0.957, 0.064),
            (0.365, -0.067, 0.915, 0.056),
            (0.348, 0.008, 0.876, 0.052),
            (0.390, 0.024, 0.840, 0.050),
            (0.432, -0.029, 0.800, 0.044),
            (0.405, -0.080, 0.757, 0.039),
            (0.357, -0.074, 0.721, 0.029),
            (0.366, -0.051, 0.682, 0.018),
            (0.408, -0.046, 0.666, 0.002),
        ]
        self.lock([(s * x, y, z, w) for x, y, z, w in path], 0.81, 42, 12, twist=1.4)
        for k in (-1, 1):
            edge = []
            for i, (x, y, z, w) in enumerate(path):
                a = i * 0.79 + k * 1.04
                edge.append(
                    (
                        s * (x + w * 0.77 * sin(a)),
                        y - w * (0.63 + 0.23 * cos(a)),
                        z + w * 0.19 * cos(a) + 0.008 * k * i / 11,
                        w * 0.34,
                    )
                )
            self.lock(edge, 0.79, 33, 7, twist=0.39)
        # Rounded satin bow loops with folded inner edges and a pearl centre.
        for k in (-1, 1):
            self.lock(
                [
                    (0.300 * s, -0.139, 1.332, 0.021),
                    ((0.300 - 0.010 * k) * s, -0.147, 1.332 + 0.034 * k, 0.031),
                    ((0.300 - 0.017 * k) * s, -0.138, 1.332 + 0.063 * k, 0.049),
                    ((0.300 - 0.023 * k) * s, -0.113, 1.332 + 0.073 * k, 0.044),
                    ((0.300 - 0.038 * k) * s, -0.061, 1.332 + 0.081 * k, 0.020),
                ],
                0.58,
                10,
                10,
                PINK,
            )
            self.lock(
                [
                    (0.300 * s, -0.165, 1.332, 0.006),
                    ((0.300 - 0.018 * k) * s, -0.167, 1.332 + 0.042 * k, 0.005),
                    ((0.300 - 0.038 * k) * s, -0.164, 1.332 + 0.060 * k, 0.001),
                ],
                0.48,
                6,
                6,
                FOLD,
            )
        self.lock(
            [
                (0.300 * s, -0.110, 1.332, 0.024),
                (0.339 * s, -0.117, 1.285, 0.032),
                (0.351 * s, -0.091, 1.220, 0.027),
                (0.333 * s, -0.083, 1.172, 0.029),
            ],
            0.32,
            9,
            8,
            CORAL,
        )
        self.gem((s * 0.300, -0.163, 1.332), (0.031, 0.028, 0.032), FOLD)
        self.gem((s * 0.300, -0.189, 1.332), (0.019, 0.014, 0.019), PEARL)

    def wrapped_knot(self, side, x, y, z, radius, roll):
        # Broad combed sections twist across the surface. Turn the rolls in
        # opposite directions so the two shells meet at a visible crease.
        rings = []
        for i in range(14):
            p = pi * (i + 0.1) / 13.2
            row = []
            for j in range(26):
                a = 2 * pi * j / 26 + 1.04 * cos(p) + 0.21 * sin(p)
                wave = 6 * a - 4 * cos(p) - 0.66 * sin(p)
                r = radius * (
                    1 + (0.067 * cos(wave) + 0.015 * cos(2 * wave + 0.3)) * sin(p) ** 2
                )
                u = r * sin(p) * cos(a)
                v = r * cos(p)
                row.append(
                    (
                        side * (x + u * cos(roll) - v * sin(roll)),
                        y + 0.96 * r * sin(p) * sin(a),
                        z + u * sin(roll) + v * cos(roll),
                    )
                )
            rings.append(row)
        self.parts.append(loft(rings))

    def jade_knots(self, s):
        # A small high knot, a broader one just above the ear. Offset in
        # depth too, so both are distinct when the head turns sideways.
        self.wrapped_knot(s, 0.207, -0.006, 1.414, 0.083, -0.42)
        self.wrapped_knot(s, 0.303, -0.054, 1.267, 0.092, 0.33)

        # Match the four alternating stones on the card. The gold pin is
        # threaded through the hair rather than floating in front of it.
        stones = [
            (0.232, -0.171, 1.39, 0.023, JADE),
            (0.266, -0.183, 1.353, 0.022, PEARL),
            (0.294, -0.184, 1.31, 0.023, JADE),
            (0.312, -0.177, 1.264, 0.019, PEARL),
        ]
        pin = [(s * 0.196, -0.094, 1.373, 0.004)]
        pin.extend((s * x, y, z, 0.004) for x, y, z, _, _ in stones)
        pin.append((s * 0.319, -0.17, 1.204, 0.005))
        self.lock(pin, 1, 16, 7, GOLD)
        for x, y, z, r, col in stones:
            self.gem((s * x, y, z), (r, r, r), col, 10, 7)
            if col == JADE:
                self.gem(
                    (s * x - 0.008, y - r * 0.95, z + 0.009),
                    (0.006, 0.003, 0.006),
                    PEARL,
                    7,
                    4,
                )
        # A little gold plum-blossom clasp above the silk, with a seed pearl.
        for petal in range(5):
            a = 2 * pi * petal / 5
            self.gem(
                (s * (0.319 + 0.012 * sin(a)), -0.174, 1.224 + 0.012 * cos(a)),
                (0.009, 0.008, 0.011), GOLD, 7, 4, roll=-s * a,
            )
        self.gem((s * 0.319, -0.182, 1.224), (0.009, 0.007, 0.009), PEARL, 8, 5)
        self.gem((s * 0.32, -0.169, 1.201), (0.016, 0.016, 0.012), PINK, 9, 5)
        self.gem((s * 0.321, -0.17, 1.19), (0.017, 0.016, 0.005), HONEY, 8, 4)
        # A short, softly flared silk fan below the bead, clear of the bangs.
        for k in (-1, 0, 1):
            self.lock(
                [
                    (s * (0.321 + k * 0.005), -0.17, 1.189, 0.008),
                    (s * (0.324 + k * 0.01), -0.17, 1.157, 0.011),
                    (s * (0.33 + k * 0.015), -0.169, 1.11 + 0.004 * k, 0.012),
                    (s * (0.33 + k * 0.015), -0.168, 1.104 + 0.004 * k, 0.007),
                ],
                0.91,
                7,
                7,
                LIGHT if k == 0 else PINK,
            )

    def build(self):
        self.crown()
        self.bangs()
        for side in (-1, 1):
            if self.buns:
                self.jade_knots(side)
            else:
                start = len(self.parts)
                self.pony(side)
                self.mobile.extend(range(start, start + 3))
        return self.parts


def bind(obj, lining, style, lm, path):
    # Only the three locks below each ribbon move with the existing delayed
    # bones. Binding by depth alone would freeze the front half of each curl.
    face.hy3d.bake_figurine_vertex_ao(obj, "head")
    rig = face.hy3d.create_standard_hero_armature(lm)
    head, upper, tip = [
        obj.vertex_groups.new(name=k) for k in ("Head", "HairBack.1", "HairBack.2")
    ]
    head.add(list(range(len(obj.data.vertices))), 1.0, "REPLACE")
    root_z, span = getattr(style, "swing", (1.19, 0.54))
    start = len(lining["verts"])
    for index, part in enumerate(style.parts):
        end = start + len(part["verts"])
        if index in style.mobile:
            for i in range(start, end):
                t = max(0, min(1, (root_z - obj.data.vertices[i].co.z) / span))
                w = 0.63 * t * t * (3 - 2 * t)
                if w > 0:
                    head.add([i], 1 - w, "REPLACE")
                    upper.add([i], w * (1 - 0.31 * t), "REPLACE")
                    tip.add([i], w * 0.31 * t, "REPLACE")
        start = end
    assert start == len(obj.data.vertices)
    obj.modifiers.new("Armature", "ARMATURE").object = rig
    obj.parent = rig
    return face.hy3d.export_rigged_fbx(rig, [obj], path)


def main(dest, styles=COMBED, factory=None):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    lining, bake, _, pixels, skin = face.build_faceplate()
    # Keep the compressed remnants of the original ear clips inside
    # the jaw. Preserve the lip, nose, eye and eyebrow positions.
    for p in lining["verts"]:
        if p[2] < 0.982 and abs(p[0]) > 0.13:
            width = np.interp(
                p[2],
                [0.833, 0.868, 0.902, 0.951, 0.982],
                [0.082, 0.133, 0.169, 0.205, 0.235],
            )
            outer = max(0, abs(p[0]) - width)
            side = np.clip((p[1] + 0.224) / 0.056, 0, 1)
            lower = np.clip((0.982 - p[2]) / 0.044, 0, 1)
            p[0] -= np.sign(p[0]) * outer * side * lower
            p[2] += outer * side * lower * 0.37
    plate = face.bake_face_tile(bake, pixels, skin)
    # The fringe casts a faint warm shadow on the top edge of the brow.
    z = np.linspace(*face.FACE_PROJ_Z, plate.shape[0])
    shade = np.clip((z - 1.05) / 0.086, 0, 1)
    plate *= 1 - shade[:, None, None] ** 2 * np.array([0.073, 0.099, 0.087])
    art = atlas(plate, skin)
    lm = json.loads(face.LANDMARKS_FILE.read_text())
    dye = art[art[..., 3] > 0.8, :3]
    luma = float(np.median(dye @ np.array([0.299, 0.587, 0.114])))
    report = []
    for name in styles:
        folder = dest / name
        folder.mkdir(exist_ok=True, parents=True)
        bpy.ops.wm.read_factory_settings(use_empty=True)
        style = factory(name) if factory else Coiffure(name.endswith("buns"))
        obj = face.assemble([lining, *style.build()], "Hair_" + name)
        backfaces = face.count_front_backfaces(obj)
        face.write_px(art, folder / (name + "_albedo.png"))
        size = bind(obj, lining, style, lm, folder / (name + ".fbx"))
        obj.data.calc_loop_triangles()
        print("COIF", name, len(obj.data.loop_triangles), size)
        report.append(
            dict(
                id=name,
                tris=len(obj.data.loop_triangles),
                fbx_kb=size,
                base_luma_srgb=round(luma, 3),
                front_backfaces=backfaces,
            )
        )
    return report


if __name__ == "__main__":
    main(
        Path(sys.argv[sys.argv.index("--dest") + 1])
        if "--dest" in sys.argv
        else face.ART_HEADS
    )
