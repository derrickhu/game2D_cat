"""Rebuild the wardrobe's articulated wings in Blender, including the gacha set.

blender -b -t 4 --factory-startup --python-exit-code 1 \
    --python Tools/ai3d/build_jewel_wings.py -- --dest Assets/DressSort

The old groups share geometry. Each row of the UV palette is a complete
colourway. The alpha channel is surface polish, not transparency. Coordinates
in the patterns are measured from the brooch, looking at the wearer's back.
"""

import argparse
import json
import sys
from math import pi, cos, sin, sqrt, radians, hypot
from pathlib import Path

import bpy
import bmesh
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

TOOLS = Path(__file__).resolve().parent
sys.path.insert(0, str(TOOLS))
import process_hy3d_assets as rigging  # noqa: E402

TAU = pi * 2
GOLD = "!FFBE43"
PALE = "!FFE099"
IVORY = "+FFF2DB"
PINK = "+FF769E"
LEAF = "7EC84A"
MINT = "*5DE8DE"


def smooth(t):
    t = min(1, max(0, t))
    return t * t * (3 - 2 * t)


def curve(points, steps=4, closed=False):
    p = [Vector(q) for q in points]
    loop = p[-1:] + p + p[:2] if closed else p[:1] + p + p[-1:]
    out = []
    for i in range(len(loop) - 3):
        a, b, c, d = loop[i : i + 4]
        for j in range(steps):
            t = j / steps
            out.append(
                b
                + 0.5
                * t
                * (
                    (c - a)
                    + t * ((2 * a - 5 * b + 4 * c - d) + t * (3 * (b - c) + d - a))
                )
            )
    if not closed:
        out.append(p[-1])
    return out


def oval(x, z, w, h, angle=0, n=22):
    c, s = cos(radians(angle)), sin(radians(angle))
    return [
        (x + c * w * cos(a) - s * h * sin(a), z + s * w * cos(a) + c * h * sin(a))
        for a in (TAU * i / n for i in range(n))
    ]


def heart(x, z, w):
    return [
        (x + w * i, z + w * j)
        for i, j in [
            (0, 0.49),
            (0.48, 0.81),
            (0.94, 0.51),
            (0.87, -0.07),
            (0, -0.95),
            (-0.87, -0.07),
            (-0.94, 0.51),
            (-0.48, 0.81),
        ]
    ]


def star(x, z, r, n=5, notch=0.56, rot=0):
    return [
        (x + sin(a) * d, z + cos(a) * d)
        for i in range(2 * n)
        for a, d in [(pi * i / n + radians(rot), r * (notch if i % 2 else 1))]
    ]


class Wing:
    def __init__(self, name, span=1.03, height=0.679, motion=1, deep=0.236, arch=0.092):
        self.name = "wing_" + name
        self.scale = span / 160
        self.height = height
        self.motion = motion
        self.deep = deep
        self.arch = arch
        self.side = 1
        self.verts = []
        self.faces = []
        self.data = []
        self.flat = set()
        self.facet_colors = {}
        self.palette = []
        self.two_sided_trim = ()

    def both(self, fn):
        for self.side in [1, -1]:
            fn()
        self.side = 1

    def point(self, x, z, y, color, light=0.5):
        if color not in self.palette:
            self.palette.append(color)
        # Arch the upper tips over the back of the hair. The clasp stays put.
        dy = (
            self.arch * smooth((z - 1) / 53)
            + 0.018 * smooth(abs(x) / 59)
            + 0.029 * smooth((-z - 18) / 43)
        )
        self.data.append((self.palette.index(color), min(1, max(0, light))))
        self.verts.append(
            (
                x * self.side * self.scale,
                self.deep + self.scale * y + dy,
                self.height + z * self.scale,
            )
        )
        return len(self.verts) - 1

    def bridge(self, a, b):
        for i in range(len(a)):
            self.faces.append((a[i - 1], a[i], b[i], b[i - 1]))

    def cap(self, row, center):
        for i in range(len(row)):
            self.faces.append((row[i - 1], row[i], center))

    def panel(self, pts, y, d, c, steps=3, center=None, bevel=0.13, facets=False):
        """A closed, convex-section piece. Both sides are visible when worn."""
        p = curve(pts, steps, True)
        x, z = center if center else sum(p, Vector((0, 0))) / len(p)
        rim = [self.point(a, b, y, c, 0.28) for a, b in p]
        for s in [1, -1]:
            prev = rim
            for r, h, light in (
                (1 - bevel * 0.29, 0.53, 0.54),
                (1 - bevel, 0.81, 0.72),
                (0.51, 0.96, 0.59),
            ):
                if facets:
                    break
                row = [
                    self.point(
                        x + (a - x) * r,
                        z + (b - z) * r,
                        y + s * h * d,
                        c,
                        light + 0.12 * (b - z) / 40,
                    )
                    for a, b in p
                ]
                self.bridge(prev, row)
                prev = row
            if facets:
                self.flat.update(range(len(self.faces), len(self.faces) + len(p)))
            self.cap(prev, self.point(x, z, y + s * d, c, 0.48 if not facets else 0.88))

    def bead(self, x, z, y, r, c=IVORY, rz=None, ry=None, n=10, m=6, angle=0):
        rz = rz or r
        ry = ry or r
        a = radians(angle)
        u, v = cos(a), sin(a)

        def vertex(t, p):
            dx, dz = r * sin(t) * cos(p), rz * cos(t)
            return self.point(
                x + dx * u - dz * v,
                z + dz * u + dx * v,
                y + ry * sin(t) * sin(p),
                c,
                0.52 + 0.29 * cos(t) - 0.12 * abs(cos(p)) * sin(t),
            )

        prev = None
        for i in range(1, m):
            row = [vertex(pi * i / m, j * TAU / n) for j in range(n)]
            if prev:
                self.bridge(prev, row)
            else:
                self.cap(row, vertex(0, 0))
            prev = row
        self.cap(prev, vertex(pi, 0))

    def wire(self, pts, y, r, c=GOLD, steps=4, n=7, loop=False, depth=1):
        """Sweep a variable elliptical cross-section along the sewing line."""
        p = curve([(a, b, t[0] if t else r) for a, b, *t in pts], steps, loop)
        rows = []
        for i, (x, z, w) in enumerate(p):
            v = (
                p[(i + 1) % len(p) if loop else min(i + 1, len(p) - 1)]
                - p[i - 1 if i or loop else 0]
            )
            k = max(0.001, w) / max(0.001, hypot(v.x, v.y))
            row = []
            for j in range(n):
                a = j * TAU / n
                row.append(
                    self.point(
                        x - k * v.y * cos(a),
                        z + k * v.x * cos(a),
                        y + depth * w * sin(a),
                        c,
                        0.42 + 0.29 * abs(sin(a)),
                    )
                )
            if rows:
                self.bridge(rows[-1], row)
            rows.append(row)
        if loop:
            self.bridge(rows[-1], rows[0])
        else:
            for i in (0, -1):
                self.cap(rows[i], self.point(p[i].x, p[i].y, y, c))

    def drop(self, x, z, u, v, y, w, c, d=0.66, round_tip=True):
        vx, vz = u - x, v - z
        profile = (
            [(0, 0.24), (0.24, 0.76), (0.64, 1), (0.88, 0.72), (0.969, 0.40), (1, 0.06)]
            if round_tip
            else [(0, 0.16), (0.32, 0.89), (0.55, 1), (0.84, 0.60), (1, 0.018)]
        )
        self.wire(
            [(x + vx * t, z + vz * t, w * r) for t, r in profile],
            y,
            w,
            c,
            steps=2,
            n=10,
            depth=d,
        )

    def jewel(self, x, z, y, w, h, c):
        self.bead(x, z, y, w, c, h, w * 0.68, 14, 9)
        self.bead(
            x - w * 0.32,
            z + 0.39 * h,
            y + w * 0.56,
            0.17 * w,
            "+FFFCED",
            0.21 * w,
            0.08 * w,
            7,
            4,
        )

    def flower(self, x, z, y, r, c, mid=GOLD, n=5, face=1):
        for i in range(n):
            t = TAU * i / n
            self.bead(
                x + 0.61 * r * sin(t),
                z + 0.61 * r * cos(t),
                y,
                0.41 * r,
                c,
                0.55 * r,
                0.35 * r,
                9,
                6,
                -360 * i / n,
            )
        self.bead(x, z, y + face * 0.26 * r, 0.44 * r, mid, n=10)

    def bow(self, x, z, y, w, c, knot, tail=True):
        if tail:
            path = [
                (-0.08, 0),
                (0.38, -0.07),
                (0.87, -1.18),
                (0.47, -1.07),
                (0.20, -1.44),
            ]
            self.panel([(x + i * w, z + j * w) for i, j in path], y - 2, 0.14 * w, c, 2)
        self.wire(
            [
                (x + 0.1 * w, z, 0.23 * w),
                (x + 0.44 * w, z + 0.085 * w, 0.39 * w),
                (x + 0.86 * w, z + 0.12 * w, 0.58 * w),
                (x + 1.16 * w, z + 0.07 * w, 0.48 * w),
                (x + 1.26 * w, z + 0.07 * w, 0.08 * w),
            ],
            y,
            0.42 * w,
            c,
            n=12,
            depth=0.70,
        )
        if self.side == 1:
            self.bead(x, z, y + 2, 0.31 * w, knot, 0.36 * w, 0.26 * w, 12)

    def check_outer_trim(self, bvh):
        """Check what a camera can actually see, not just palette membership.

        Work in the local pattern units. Ignore the centre behind the doll
        and keep only the first surface hit, separately for each quadrant.
        """
        if not self.two_sided_trim:
            return
        for side in (-1, 1):
            for direction in (1, -1):
                hits = dict.fromkeys(self.two_sided_trim, 0)
                for x in range(44, 76):
                    for z in range(-24, 55):
                        origin = (
                            side * x * self.scale,
                            -direction,
                            self.height + z * self.scale,
                        )
                        idx = bvh.ray_cast(origin, (0, direction, 0))[2]
                        if idx is None:
                            continue
                        swatch = self.palette[self.data[self.faces[idx][0]][0]]
                        if swatch in hits:
                            hits[swatch] += 1
                for trim, count in hits.items():
                    # Tiny slivers poking through the seam don't count.
                    if count < 32:
                        view = "front" if direction == 1 else "back"
                        raise ValueError(
                            f"{self.name} {view} side {side} obscures {trim} ({count} hits)"
                        )

    def write(self, dest, lm):
        bpy.ops.wm.read_factory_settings(use_empty=True)
        # Narrow mount, behind the costume. All hardware is part of one skin.
        if self.name not in ("wing_star_halo", "wing_silk_ribbons"):
            self.bead(
                0,
                0,
                -(self.deep - 0.086) / self.scale * 0.5,
                6.8,
                "BC794C",
                6.8,
                (self.deep - 0.064) / self.scale * 0.5,
            )
        mesh = bpy.data.meshes.new(self.name)
        mesh.from_pydata(self.verts, [], self.faces)
        if mesh.validate():
            raise RuntimeError("invalid topology " + self.name)
        for p in mesh.polygons:
            p.use_smooth = p.index not in self.flat
        bm = bmesh.new()
        bm.from_mesh(mesh)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        bm.to_mesh(mesh)
        bm.free()
        mesh.update()
        obj = bpy.data.objects.new(self.name, mesh)
        bpy.context.collection.objects.link(obj)
        # Short-range occlusion separates adjacent feathers and inset gemstones.
        bvh = BVHTree.FromPolygons(self.verts, self.faces)
        self.check_outer_trim(bvh)
        ao = []
        for v in mesh.vertices:
            n = v.normal
            u = n.orthogonal().normalized()
            b = n.cross(u)
            blocked = 0
            for i in range(12):
                theta = i * 2.39996
                r = sqrt((i + 0.5) / 12)
                direction = n * sqrt(1 - r * r) + r * (u * cos(theta) + b * sin(theta))
                hit = bvh.ray_cast(v.co + n * 0.0015, direction, 0.048)[3]
                if hit is not None:
                    blocked += 1 - hit / 0.048
            ao.append(1 - 0.48 * blocked / 12)
        # Denoise contact shadows on broad fabric panels without rounding facets.
        incident = [set() for _ in ao]
        for edge in mesh.edges:
            i, j = edge.vertices
            incident[i].add(j)
            incident[j].add(i)
        ao = [
            0.58 * a + 0.42 * sum(ao[j] for j in nn) / len(nn)
            for a, nn in zip(ao, incident)
        ]
        uv = mesh.uv_layers.new(name="Swatches")
        col = mesh.color_attributes.new(name="Col", type="BYTE_COLOR", domain="CORNER")
        mesh.color_attributes.active_color = col
        for tint in self.facet_colors.values():
            if tint not in self.palette:
                self.palette.append(tint)
        has_dyes = any(isinstance(c, tuple) for c in self.palette)
        height = 128 if has_dyes else 32
        width = 256 if len(self.palette) > 8 else 128
        pal = np.ones((height, width, 4), np.float32)
        assert len(self.palette) <= 16
        for i, swatches in enumerate(self.palette):
            for j, color in enumerate(
                swatches
                if isinstance(swatches, tuple)
                else (swatches,) * (3 if has_dyes else 1)
            ):
                metal = {"!": 1, "+": 0.61, "*": 0.81, ".": 0.12}.get(color[0], 0.35)
                rgb = np.frombuffer(bytes.fromhex(color[-6:]), np.uint8) / 255
                for row in range(32):
                    t = (row - 16) / 22
                    if color == "*B498FC":
                        rgb = np.array([0.64, 0.64, 0.97]) + np.array(
                            [0.12 * sin(11 * t), 0.19 * cos(10 * t), 0]
                        )
                    pal[32 * j + row, 16 * i : 16 * i + 16] = (
                        *np.clip(
                            rgb * (1 + t * np.array([0.31, 0.34, 0.31]))
                            + max(t, 0) * 0.051,
                            0,
                            1,
                        ),
                        metal,
                    )
        for loop in mesh.loops:
            i = loop.vertex_index
            index, light = self.data[i]
            uv.data[loop.index].uv = (
                (16 * index + 8) / width,
                (5.5 + light * 22) / height,
            )
            col.data[loop.index].color = (1, 1, 1, ao[i])
        for face_index, tint in self.facet_colors.items():
            # Shared ridge vertices, independent UVs on each triangular cut.
            for i in mesh.polygons[face_index].loop_indices:
                uv.data[i].uv.x = (16 * self.palette.index(tint) + 8) / width
        rig = rigging.create_standard_hero_armature(lm)
        chest, left, right = [
            obj.vertex_groups.new(name=k) for k in ("Chest", "Wing.L", "Wing.R")
        ]
        for i, (x, y, z) in enumerate(self.verts):
            t = self.motion * smooth((abs(x) - 0.033) / 0.118)
            if t < 1:
                chest.add([i], 1 - t, "REPLACE")
            if t > 0:
                (left if x > 0 else right).add([i], t, "REPLACE")
        mod = obj.modifiers.new("Armature", "ARMATURE")
        mod.object = rig
        obj.parent = rig
        if self.name in ("wing_aqua", "wing_rose"):
            loc = dest / "Resources/Dress3D"
            model = loc / "Models" / (self.name + ".fbx")
            tex = loc / "Textures" / (self.name + ".png")
        else:
            loc = dest / "ArtCdn/Wings" / self.name
            model = loc / (self.name + ".fbx")
            tex = loc / (self.name + "_albedo.png")
        model.parent.mkdir(parents=True, exist_ok=True)
        tex.parent.mkdir(parents=True, exist_ok=True)
        im = bpy.data.images.new(self.name, width=width, height=height, alpha=True)
        im.colorspace_settings.name = "Non-Color"
        im.alpha_mode = "CHANNEL_PACKED"
        im.pixels.foreach_set(pal.ravel())
        im.filepath_raw = str(tex)
        im.file_format = "PNG"
        im.save()
        mesh.calc_loop_triangles()
        size = rigging.export_rigged_fbx(rig, [obj], model)
        print(
            "WING",
            self.name,
            len(mesh.vertices),
            len(mesh.loop_triangles),
            len(self.palette),
            size,
            flush=True,
        )


# Everyday sets. Each tuple follows the three stable catalogue IDs.
def filigree(pearl):
    w = Wing("butterfly_cape" if pearl else "aqua", 1.06)
    if pearl:
        base = (".E6959F", ".F6A224", ".5FC8B3")
        inner = ("+F7CEC5", "+FFCE58", "+8AEBDC")
        tip = ("+E998AB", "!FFAC27", "+52C8B4")
        bead = ("+FFEDD7", "!FFDC7C", "+FFF3D6")
        upper = [
            (2, 0),
            (12, 32),
            (36, 58),
            (63, 69),
            (77, 65),
            (79, 50),
            (72, 28),
            (66, 7),
            (56, -1),
            (27, -4),
        ]
        lower = [
            (4, -1),
            (42, -2),
            (58, -11),
            (61, -28),
            (53, -45),
            (38, -54),
            (18, -49),
            (9, -28),
        ]
    else:
        base = ("*42C8C6", "*79D9EA", "*7275EB")
        inner = ("*85EEE4", "*ACF2FA", "*A9A9FF")
        tip = base
        upper = [
            (2, 0),
            (13, 34),
            (33, 56),
            (60, 68),
            (76, 65),
            (80, 56),
            (74, 41),
            (68, 17),
            (59, 7),
            (44, 1),
            (24, -2),
        ]
        lower = [
            (3, -1),
            (38, 1),
            (51, -9),
            (49, -26),
            (38, -38),
            (28, -43),
            (18, -40),
            (11, -25),
        ]

    w.two_sided_trim = (inner, GOLD, bead) if pearl else (inner, GOLD)

    def side():
        for path, center in [(upper, (41, 31)), (lower, (30, -19))]:
            w.panel(path, 0, 3.4, base, 4, center)
        if pearl:
            w.drop(43, -40, 62, -63, 0, 8, tip)
            for face in (1, -1):
                w.panel(
                    [
                        (5, 1),
                        (17, 31),
                        (33, 48),
                        (49, 54),
                        (60, 49),
                        (57, 30),
                        (52, 13),
                        (46, 7),
                        (26, 3),
                    ],
                    face * 3.14,
                    0.85,
                    inner,
                    3,
                    (31, 21),
                )
                w.panel(
                    [(7, -5), (41, -6), (50, -16), (45, -35), (32, -43), (17, -35)],
                    face * 3.35,
                    0.92,
                    inner,
                )
                branches = [
                    [(5, 0), (16, 32), (35, 54), (57, 61), (66, 58)],
                    [(7, 3), (35, 44), (48, 47), (65, 48)],
                    [(7, 2), (35, 29), (50, 35), (63, 34)],
                    [(6, 1), (38, 18), (57, 23), (62, 21)],
                    [(5, 1), (28, 7), (54, 10), (60, 7)],
                    [(4, 0), (23, -1), (44, -1), (53, -11)],
                    [(5, -1), (34, -10), (46, -17), (49, -22)],
                    [(6, -2), (30, -16), (40, -29), (44, -36)],
                    [(6, -3), (21, -21), (29, -36), (34, -45)],
                    [(5, -3), (11, -22), (15, -37), (23, -43)],
                ]
                for p in branches:
                    w.wire(
                        p,
                        face * 4.81,
                        1.17,
                        GOLD,
                        steps=4 if face > 0 else 3,
                        n=7 if face > 0 else 6,
                    )
                for i, (x, z) in enumerate(
                    [
                        (66, 57),
                        (67, 43),
                        (65, 32),
                        (63, 20),
                        (60, 8),
                        (54, -12),
                        (52, -24),
                        (46, -35),
                        (35, -45),
                        (24, -45),
                    ]
                ):
                    r = 5.25 if i == 0 else 3.52
                    w.bead(
                        x,
                        z,
                        face * 4.65,
                        r + 0.77,
                        GOLD,
                        ry=1.8,
                        n=10 if face > 0 else 8,
                        m=6 if face > 0 else 4,
                    )
                    w.bead(x, z, face * 5.9, r, bead, n=10, m=6)
        else:
            w.wire(
                [
                    (34, -29, 6),
                    (41, -42, 4),
                    (48, -55, 5),
                    (50, -62, 9),
                    (49, -69, 6),
                    (48, -72, 0.5),
                ],
                0,
                5,
                tip,
                n=10,
            )
            for face in (1, -1):
                w.panel(
                    [
                        (7, 3),
                        (22, 38),
                        (45, 56),
                        (67, 60),
                        (65, 43),
                        (52, 24),
                        (38, 13),
                    ],
                    face * 3.15,
                    1,
                    inner,
                )
                for p in [
                    [(5, 0), (24, 22), (44, 47), (66, 57, 0.24)],
                    [(7, 0), (26, 17), (44, 28), (62, 31, 0.26)],
                    [(6, 1), (34, 10), (51, 13), (58, 13, 0.14)],
                    [(34, 35), (45, 39), (62, 42, 0.25)],
                    [(7, 1), (31, -3), (43, -8), (49, -17, 0.27)],
                    [(6, 0), (22, -8), (39, -29, 0.12)],
                    [(5, 0), (19, -14), (26, -30), (26, -37, 0.25)],
                    [(21, -12), (15, -21), (16, -32, 0.15)],
                    [(4, 0), (15, -2), (34, -28), (46, -55, 0.21)],
                ]:
                    w.wire(p, face * 4.45, 1.25, GOLD, n=7)
        # A single rolled leading edge closes the gap between the two
        # enamel faces, also when seen edge-on.
        w.wire(upper[:6] if pearl else upper[:7], 0, 1.63, GOLD, depth=1.78)

    w.both(side)
    if pearl:
        w.bead(0, 0, 5, 9, GOLD, 15, 6, 16, 9)
        w.jewel(0, 0, 8, 8, 13, bead)
    else:
        w.jewel(0, 0, 6, 8, 8, GOLD)
    return w


def roses():
    w = Wing("rose", 1)
    c = (".FF856C", ".B43F75", ".F4B45C")
    heart_c = ("+FF467B", "+EA4785", "+FF9C51")
    w.two_sided_trim = (heart_c,)

    def side():
        for s in [1, -1]:
            p = [
                (1, 1),
                (9, 39),
                (24, 59),
                (44, 65),
                (54, 60),
                (56, 56),
                (68, 54),
                (74, 45),
                (72, 39),
                (79, 32),
                (76, 18),
                (55, 4),
                (20, -3),
            ]
            p = [(x, z * s * (1 if s == 1 else 0.90)) for x, z in p]
            w.panel(p, 0, 8, c, 4, (39, s * 31), 0.35)
            w.wire(p, 0, 1.2, PALE, 3, loop=True)
        mid = [
            (3, 1),
            (31, 20),
            (51, 23),
            (70, 19),
            (78, 8),
            (77, -7),
            (68, -17),
            (47, -21),
            (18, -12),
        ]
        w.panel(mid, 8, 7, c, 4, (42, 0), 0.33)
        w.wire(mid, 8.8, 1.45, GOLD, 3, loop=True)
        w.wire(
            [(4, 0, 3.7), (28, 3, 4.5), (52, 6, 3.6), (70, 4, 0.2)],
            15.1,
            1.3,
            c,
            depth=0.5,
        )
        for j in [1, -1]:
            w.wire(
                [(4, 0, 1.9), (28, 25 * j, 3.3), (55, 43 * j, 0.2)],
                7,
                1,
                c,
                n=8,
                depth=0.64,
            )
        w.panel(heart(43, 43, 9), 8.8, 4, heart_c, 4)
        w.panel(heart(56, 36, 8), -7.4, 3.6, heart_c, 4)
        w.bead(59, 39, -10.55, 1.55, IVORY, n=7, m=4)
        for sign in (1, -1):
            w.wire(
                [(13, sign * 3, 0.24), (40, sign * 15, 1.2), (65, sign * 26, 0.16)],
                -7.9,
                1,
                PALE,
                n=6,
            )
        w.wire([(16, 0, 1), (38, 5, 1.2), (69, 6, 0.2)], -5.6, 1, c)

    w.both(side)
    w.jewel(0, 0, 13, 10, 10, GOLD)
    return w


def petal():
    w = Wing("sakura_petal", 1.02)
    c = (".FE9CAC", ".FF925F", ".C08CE5")
    w.two_sided_trim = (".FFE6CD",)

    def side():
        for s in [1, -1]:
            tips = (
                [(70, 58), (77, 34), (69, 13)]
                if s == 1
                else [(67, 16), (56, 41), (35, 54)]
            )
            for j, (x, z) in enumerate(tips[::-1]):
                w.drop(2, 3 * s, x, z * s, j * 2.35, 15.8, c, 0.53)
            for j, (x, z) in enumerate([(48, 11), (48, 26), (42, 42)]):
                w.drop(4, 3 * s, x, z * s, 11 + j * 1.68, 9.3, ".FFE6CD")
                w.drop(10, 3 * s, x + 11, z * s, -7.4 - j * 0.92, 8.9, ".FFE6CD", 0.48)

    w.both(side)
    w.flower(0, 0, 19, 13, "!FFB229", "!FFE263", 7)
    return w


def feathers(kind):
    angel = kind == "angel_feather"
    w = Wing(kind, 1.035, 0.723)

    def side():
        palette = (
            [(".F4E3CD", ".FFE66E", ".FFACCA")] * 3
            if angel
            else [".FF79B1", ".DA89F4", ".FCB3EA"]
            if kind == "spool_11"
            else [".F4E2E1", ".F6E7E0", ".F9ECDB"]
        )
        flip = -1 if kind == "spool_11" else 1
        for j, (x, z) in enumerate(
            [(24, -31), (39, -34), (54, -32), (69, -22), (78, -7), (80, 12), (76, 31)]
        ):
            w.drop(
                5 + (6 - j) * 1.82,
                4,
                x,
                z * flip + (17 * j / 6 if kind == "spool_16" else 0),
                j * 1.15,
                9.2,
                palette[0],
                0.61,
                kind != "spool_16",
            )
        for i, (x, z) in enumerate([(35, -17), (48, -6), (53, 8), (51, 24)]):
            w.drop(5, 1, x, z * flip, 9 + i * 1.7, 8.8, palette[1])
            lift = 6 if kind == "spool_16" else 0
            w.drop(
                12,
                2,
                x + 9,
                z * flip + lift,
                -4.2 - i * 1.4,
                8.9,
                palette[1],
                0.60,
                kind != "spool_16",
            )
        for j, (x, z) in enumerate([(43, -11), (47, 3), (44, 17)]):
            w.drop(7, 0, x, z * flip, -9.5 - j, 7.5, palette[2], 0.55)
        if kind == "spool_11":
            w.panel(heart(45, 6, 8.3), -14, 2.4, GOLD, 3)
            w.panel(heart(45, 6, 6.1), -16.1, 2, "!FF3A78", 3)
        elif kind == "spool_16":
            w.bead(43, 2, -13, 5.6, "7EB9F8", 8, 3, angle=-35)
            w.bead(49, 6, -14, 4.25, IVORY)

        if kind == "spool_11":
            w.wire(
                [
                    (4, 0, 6),
                    (22, 13, 8),
                    (36, 25, 11),
                    (47, 29, 10),
                    (60, 22, 5),
                    (63, 18, 0.25),
                ],
                15,
                9,
                palette[2],
                n=11,
            )
            w.drop(45, 22, 21, -2, 18, 9, palette[2])
        else:
            for i, (x, z) in enumerate([(29, -6), (31, 6), (33, 17)]):
                w.drop(6, 0, x, z, 15 + i * 2, 7, palette[2])
        if kind == "spool_16":
            w.bow(0, 2, 22, 18, "7EB9F8", "+FFF3EA")

    w.both(side)
    if kind == "spool_16":
        w.bead(0, 1, 26, 9, GOLD, ry=4)
        w.jewel(0, 1, 30, 7, 7, IVORY)
    elif kind == "spool_11":
        w.panel(heart(0, 4, 21), 19, 6, GOLD, 4)
        w.panel(heart(0, 4, 16), 24, 6, "!FF3A78", 4)
        w.bead(-8, 10, 29, 3, IVORY, 2, 1)
    else:
        w.panel(heart(0, 0, 16), 16, 9, (".FFF5E6", "+FFE577", "+FFBFD9"), 4)
    return w


def scroll():
    w = Wing("crystal_fairy")
    c = ("*9DDAF4", "*DEA8F6", "*57E4AA")
    dark = ("*B8A5DB", "*CA8ADC", "*45BB8D")

    def side():
        for j, (x, z) in enumerate([(54, 2), (71, 15), (77, 31), (77, 45), (72, 61)]):
            w.drop(5, 3, x, z, j * 1.45, 11.5, dark if j == 4 else c)
        w.panel(
            [(5, 0), (43, -3), (55, -16), (51, -36), (38, -47), (18, -38)],
            0,
            6,
            dark,
            4,
        )
        w.drop(6, -1, 44, -28, 5, 12, c)
        w.drop(44, -39, 62, -63, 1, 7, dark)
        w.wire(
            [
                (7, -2),
                (5, 15),
                (16, 35),
                (39, 53),
                (65, 63),
                (76, 58),
                (75, 45, 0.7),
            ],
            5.25,
            2.9,
            GOLD,
            depth=2.65,
        )
        for y, offset in [(13.25, 0), (-3.6, 16)]:
            w.wire(
                [
                    (22 + offset, 53 if y < 0 else 43, 1),
                    (37 + offset, 42),
                    (46 + offset, 34),
                    (43 + offset, 26),
                    (37 + offset, 26),
                    (36 + offset, 31, 2.7),
                ],
                y,
                2.7,
                GOLD,
            )
            if y < 0:
                w.wire(
                    [
                        (22, -3),
                        (39, -4),
                        (52, -12),
                        (54, -24),
                        (50, -30),
                        (45, -26),
                        (46, -22, 2.35),
                    ],
                    -6.25,
                    2.4,
                    GOLD,
                )
                w.bead(56, 31, y - 1, 3, IVORY)
        y = 10
        w.wire(
            [(7, 1), (18, 1), (24, 7), (21, 13), (16, 12), (15, 8, 2.3)],
            y,
            2.6,
            GOLD,
        )
        w.wire(
            [
                (7, -3),
                (36, -4),
                (52, -12),
                (55, -26),
                (46, -39),
                (34, -40),
                (31, -31),
                (36, -26),
                (40, -29, 2.2),
            ],
            y,
            2.55,
            GOLD,
        )
        w.wire(
            [(7, -3), (15, -28), (24, -40), (39, -44), (47, -41, 0.5)],
            y,
            2.15,
            GOLD,
        )

    w.both(side)
    w.jewel(0, 0, 10, 5.8, 9, IVORY)
    return w


def crystals(kind):
    special = kind != "ice_snowflake"
    w = Wing(kind, 1.035, 0.674)
    c = ("*B7ECFF", "*6AFFC1", "*4FAEFF")
    pale = ("*F1FEFF", "*C8FFE2", "*87F1FF")
    lilac = kind == "spool_39"
    if special:
        c = "*A25BE2" if lilac else "*8CBFFF"
        pale = "*E095FA" if lilac else "*DFC3FF"

    def shard(x, z, a, b, y, r):
        d = hypot(a - x, b - z)
        dx, dz = (a - x) / d, (b - z) / d

        # Triangular split facets meet on the ridge. Colour each facet in
        # the surface itself so nothing can peel away when the wings turn.
        def pt(t, q, h):
            return (x + dx * t * d - dz * q * r, z + dz * t * d + dx * q * r, y + h * r)

        edge = [
            pt(0, 0, 0),
            pt(0.37, 1, 0),
            pt(0.68, 0.87, 0),
            pt(1, 0, 0),
            pt(0.68, -0.87, 0),
            pt(0.37, -1, 0),
        ]
        ring = [w.point(*pos, c, 0.34) for pos in edge]
        for s in [-1, 1]:
            top = [
                pt(0.33, 0, s * 0.49),
                pt(0.61, 0.23, s * 0.72),
                pt(0.76, 0, s * 0.51),
                pt(0.58, -0.31, s * 0.68),
            ]
            palette = [c, pale, c, c, pale, c, c, pale, c, c]
            if special:
                palette[2] = "*43D6EC" if not lilac else "*CD8DFC"
                palette[8] = "*8698FA" if not lilac else "*A06CEB"
            indices = ring + [w.point(*pos, c, 0.88) for pos in top]
            for j, tri in enumerate(
                [
                    (0, 1, 6),
                    (1, 7, 6),
                    (1, 2, 7),
                    (2, 8, 7),
                    (2, 3, 8),
                    (3, 4, 8),
                    (4, 9, 8),
                    (4, 5, 9),
                    (5, 6, 9),
                    (5, 0, 6),
                    (6, 7, 9),
                    (9, 7, 8),
                ]
            ):
                w.flat.add(len(w.faces))
                w.facet_colors[len(w.faces)] = palette[j % 10]
                w.faces.append(tuple(indices[i] for i in tri))

    def side():
        if special:
            for i, (x, z, r) in enumerate(
                [
                    (33, -62, 9),
                    (62, -46, 14),
                    (76, 29, 10),
                    (39, 59, 11),
                    (75, 56, 14),
                    (80, 0, 15),
                ]
            ):
                shard(2, 0, x, z, i * 2.75, r)
            for i, (x, z) in enumerate([(42, 32), (38, -31), (49, 0)]):
                shard(1, 0, x, z, 17 + i, 8)
        else:
            for s in [-1, 1]:
                for x, z, a, b, r in [
                    (28, 21, 39, 66, 10),
                    (31, 20, 75, 29, 9),
                    (2, 1, 78, 61, 13),
                    (2, 1, 28, 45, 7),
                    (3, 2, 45, 9, 8),
                ]:
                    shard(x, s * z, a, b, 3 if x < 4 else 0, r)

    w.both(side)
    if special:
        frost = "+FFABDF" if lilac else "+F6FEFF"
        for i in range(6):
            t = i * pi / 3

            def p(length, k=0):
                return length * sin(t) + k * cos(t), length * cos(t) - k * sin(t)

            w.wire([p(2), p(26)], 29, 2.2, frost, 1)
            w.bead(*p(26), 29, 2.65, frost, n=7, m=4)
            for s in [-1, 1]:
                w.drop(*p(12), *p(22, 7 * s), 29, 2.25, frost)
        w.bead(0, 0, 29, 9, frost, ry=6)
        w.jewel(0, 0, 36, 7, 7, c)
        for j in [-1, 1]:
            for a, b in [(46, 33), (59, -1), (28, -38)]:
                w.panel(
                    star(a * j, b, 5.6 if lilac else 5.2, 4, 0.38),
                    24,
                    1,
                    IVORY,
                    1,
                    facets=True,
                )
        w.wire([(0, -22), (0, -29)], 14, 1.1, frost)
        shard(0, -28, 0, -59, 14, 9)
    else:
        # The original thumbnail has a raised centre crystal and short
        # paired tips at the bottom, not two flat fans meeting at the spine.
        shard(0, -25, 0, 23, 16, 14)
        for s in (-1,1):
            shard(0, -8, 13*s, -41, 10, 7)
            shard(s*31, 15, s*49, 36, 13, 7)
            shard(s*33, -14, s*54, -34, 13, 7)
    return w


def moon(w, x, z, y, r, c=GOLD):
    w.wire(
        [
            (x - r * 0.22, z + r * 0.88, 0.24 * r * 0.14),
            (x - 0.72 * r, z + 0.48 * r, 0.28 * r),
            (x - 0.77 * r, z - 0.27 * r, 0.37 * r),
            (x - 0.3 * r, z - 0.72 * r, 0.4 * r),
            (x + 0.43 * r, z - 0.76 * r, 0.30 * r),
            (x + 0.9 * r, z - 0.32 * r, 0.028 * r),
        ],
        y,
        1,
        c,
        steps=5,
        n=12,
    )


def halo():
    w = Wing("star_halo", 0.98, 0.93, 0, 0.38, 0)
    c = ("!FFBF3D", "+79E2C0", "+FF7899")
    w.wire(oval(0, 0, 62, 60), 0, 6, c, steps=2, n=10, loop=True)
    for i in [0, 1, 2, 4, 5]:
        a = pi * i / 3
        w.panel(
            star(
                62 * sin(a),
                60 * cos(a),
                18 if i == 0 else 15,
                notch=0.65,
                rot=-12 if i == 1 else 0,
            ),
            4,
            8,
            c,
            4,
            bevel=0.39,
        )
    for s in (-1, 1):
        w.panel(star(60 * s, -4, 10.8, notch=0.56), -6, 4, c, 3, bevel=0.3)
        for z in (-18, 12):
            w.bead(59 * s, z, -5, 2.55, IVORY, n=8, m=5)
    moon(w, 0, -52, 9, 22, c)
    return w


def clouds():
    w = Wing("cloud_rainbow", 1, 0.82, 0, 0.315, 0.151)
    for i, c in enumerate(
        [
            ("+83C8FF", "+B5FFAF", "+A5D6FF"),
            ("+91EA83", "+FFDF58", "+9998FE"),
            ("+FFCD43", "+FFAF26", "+AA75EB"),
            ("+FF77AE", "+FF8F23", "+DF97FE"),
        ]
    ):
        r = 24 + i * 12
        w.wire(
            [(cos(a * pi / 20) * r, sin(a * pi / 20) * r - 16) for a in range(21)],
            -5,
            7.2,
            c,
            n=10,
            steps=2,
        )

    def side():
        for i, (x, z, r) in enumerate(
            [(29, -16, 25), (54, -10, 18), (66, -24, 14), (44, -30, 17), (16, -31, 22)]
        ):
            w.bead(
                x,
                z,
                i * 3,
                r,
                (".F7E6D5", ".FFF1C8", ".EDD4FF"),
                r * 0.93,
                r * 0.8,
                14,
                8,
            )
        w.panel(star(53, -5, 16, notch=0.61), 23, 7, GOLD, 3, bevel=0.36)
        w.panel(star(61, -19, 12, notch=0.60), -12, 5, GOLD, 3, bevel=0.35)

    w.both(side)
    return w


def scarf():
    w = Wing("silk_ribbons", 1.04, 0.694, 0.42, 0.337, 0.076)
    c = ("FFA6A4", "D51E41", "35B3EA")
    # Centreline, then a continuously twisting half-width vector. The shaped
    # gold piping follows each edge in 3-D, including the underside of a curl.
    spine = curve(
        [
            (0, 53, -4),
            (24, 53, -4),
            (44, 49, 0),
            (53, 37, 8),
            (48, 24, 15),
            (37, 12, 14),
            (34, 0, 5),
            (47, -10, 1),
            (54, -25, 7),
            (48, -38, 17),
            (32, -50, 17),
            (25, -61, 9),
        ],
        6,
    )
    width = []
    for i, mid in enumerate(spine):
        t = spine[min(i + 1, len(spine) - 1)] - spine[max(i - 1, 0)]
        if i == 0:
            t = Vector((1, 0, 0))
        u = Vector((-t.y, t.x, 0)).normalized()
        # Let the piping roll through depth without collapsing the ribbon.
        roll = 0.72 * sin(4 * pi * i / len(spine)) * smooth(i / 18)
        width.append(u * (11.8 * cos(roll)) + Vector((0, 0, 11.8 * sin(roll))))

    def side():
        edges = [[], []]
        prev = None
        for i, (mid, u) in enumerate(zip(spine, width)):
            tangent = spine[min(i + 1, len(spine) - 1)] - spine[max(i - 1, 0)]
            if i == 0:
                tangent = Vector((1, 0, 0))
            n = tangent.cross(u).normalized()
            row = []
            for j in range(12):
                v = cos(j * pi / 6)
                pt = mid + u * v + n * (1.54 * sin(j * pi / 6) + 1.6 * (1 - v * v))
                # Catch a slim satin highlight on the exposed twist.
                light = 0.52 + 0.15 * sin(j * pi / 6)
                if j > 6:
                    light += 0.35 * (1 - v * v) * (0.6 - 0.4 * cos(i * TAU / 32))
                row.append(w.point(*pt, c, light))
                if j in (0, 6):
                    edges[j // 6].append(pt)
            if prev:
                w.bridge(prev, row)
            prev = row
        w.cap(row, w.point(*mid, c))
        for edge in edges:
            prev = None
            for i, p in enumerate(edge):
                t = (edge[min(i + 1, len(edge) - 1)] - edge[max(i - 1, 0)]).normalized()
                a = t.cross(width[i]).normalized()
                b = t.cross(a)
                row = [
                    w.point(
                        *(p + 1.36 * (a * sin(j * TAU / 7) + b * cos(j * TAU / 7))),
                        GOLD,
                    )
                    for j in range(7)
                ]
                if prev:
                    w.bridge(prev, row)
                else:
                    w.cap(row, w.point(*p, GOLD))
                prev = row
            w.cap(row, w.point(*p, GOLD))

    w.both(side)
    return w


def lolita():
    w = Wing("lolita_bow", 0.96, 0.636, 0.48)
    c = ("F98092", "A45B3A", "79B7F2")

    def side():
        for p, y in [
            ([(3, 1), (24, 1), (52, -54), (40, -52), (31, -61)], 0),
            ([(1, 3), (52, 12), (76, 7), (74, -25), (49, -16)], 3),
        ]:
            w.panel(p, y, 4, c, 3)
            w.wire(p, y, 1.5, IVORY, 3, loop=True)
        p = [
            (7, -3),
            (13, 16),
            (33, 27),
            (49, 25),
            (53, 10),
            (52, -11),
            (44, -18),
            (25, -15),
        ]
        w.panel(p, 10, 10, c, 4, bevel=0.36)
        w.wire(p, 11, 1.6, IVORY, 3, loop=True)
        for edge in [
            [(12, 16), (29, 27), (48, 27), (53, 14)],
            [(18, -4), (28, -19), (38, -35), (49, -51)],
            [(3, -4), (11, -24), (18, -45), (29, -61)],
        ]:
            for x, z in curve(edge, 4):
                w.bead(x, z, 6 if z < 0 else 12, 2.45, IVORY, n=6, m=4)
        w.wire([(9, 6, 1.8), (26, 9, 3.7), (44, 13, 0.16)], 18.3, 1, c)
        w.wire([(10, 1, 1.7), (25, -2, 3.2), (43, -3, 0.1)], 18.3, 1, c)
        w.panel(p, -4, 6, c, 4, bevel=0.36)
        w.wire(p, -5, 1.4, IVORY, 3, loop=True)
        w.wire([(12, 6, 1), (37, 9, 2.35), (48, 11, 0.2)], -9.5, 1, c)
        for x, z in [(65, 9), (71, 7), (75, 2), (75, -5), (75, -12), (74, -19)]:
            w.bead(x, z, 0, 2.5, IVORY, n=7, m=4)

    w.both(side)
    for r, y, c1 in [(11, 21, GOLD), (8, 24, IVORY)]:
        w.panel(
            [
                (r * x, 5 + r * z)
                for x, z in [(-0.91, -0.97), (0.91, -0.97), (0.91, 0.97), (-0.91, 0.97)]
            ],
            y,
            3,
            c1,
            5,
        )
    return w


def teddy():
    w = Wing("plush_bear", 0.59, 0.637, 0, 0.232, 0.004)
    c = (".E9B67D", ".FF9CB7", ".B3DB69")
    light = (".FFE1B3", ".FFCDCF", ".DCF7AB")
    ribbon = ("F48690", "F0567D", "86BF41")
    w.wire(oval(0, 60, 13, 13), -4, 4, c, 2, loop=True)
    w.bead(0, -26, 0, 39, c, 39, 23, 18, 12)
    w.bead(0, 23, 6, 47, c, 39, 25, 22, 13)
    w.bead(0, 12, 30, 15, light, 11, 5, 14, 8)
    w.bead(0, 17, 36, 5, "+4B211B", 3.7, 3)
    w.wire([(0, 15), (0, 8)], 35, 0.68, "51271B", 2)

    def side():
        w.bead(36, 49, 0, 17, c, n=14, m=8)
        w.bead(37, 50, 12, 10, light, n=10)
        w.bead(17, 21, 30, 4.2, "+441E1B")
        w.bead(16, 23, 33, 1, IVORY, n=6, m=4)
        w.bead(26, 12, 26, 5, ".FF8F83", 3.5, 2)
        w.bead(35, -19, 12, 12, c, 23, 13, 12, 9, 19)
        w.bead(24, -49, 22, 18, c, 19, 16, 14, 9)
        w.bead(24, -50, 34, 13, light, 14, 5, 12, 7)
        w.wire(
            [(33, 32), (51, 15), (64, -22), (55, -43), (39, -51), (22, -45)], -4, 5, c
        )
        w.wire([(58, 3), (67, 5), (70, -6), (59, -9)], 0, 1.8, GOLD, 3, loop=True)
        w.bow(0, -10, 29, 16, ribbon, ribbon)

    w.both(side)
    return w


def everyday():
    return [
        filigree(False),
        roses(),
        feathers("angel_feather"),
        scroll(),
        lolita(),
        teddy(),
        halo(),
        petal(),
        crystals("ice_snowflake"),
        filigree(True),
        clouds(),
        scarf(),
    ]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--dest", type=Path, required=True)
    ap.add_argument("--only", nargs="+")
    args = ap.parse_args(sys.argv[sys.argv.index("--") + 1 :])
    lm = json.loads((TOOLS / "out_hy3d/hero_landmarks.json").read_text())
    designs = everyday() + specials()
    for w in designs:
        if not args.only or w.name in args.only:
            w.write(args.dest, lm)


# Studio rewards. Each silhouette, brooch and moving outer section is authored
# separately; only the common jewellery primitives and rig are shared.
def honey():
    w = Wing("spool_02", 0.98)

    def side():
        upper = [
            (5, 6),
            (19, 33),
            (44, 54),
            (65, 54),
            (78, 40),
            (76, 19),
            (52, 3),
            (30, -2),
            (8, -4),
        ]
        lower = [
            (8, -4),
            (36, -3),
            (50, -14),
            (56, -33),
            (46, -46),
            (25, -42),
            (14, -31),
        ]
        for pts in (upper, lower):
            w.panel(pts, 0, 5, "*FFD477", 5)
            w.wire(pts, 2.4, 2.6, GOLD, 4, loop=True)
            w.wire(pts, -2, 1.6, PALE, 4, loop=True)
        for p in [
            [(16, 22), (31, 22), (39, 37), (31, 48)],
            [(39, 37), (54, 37), (61, 23), (54, 10), (38, 10), (31, 22)],
            [(54, 37), (63, 52)],
            [(61, 23), (77, 23)],
            [(54, 10), (57, 6)],
            [(14, -9), (28, -19), (42, -12), (45, -6)],
            [(28, -19), (24, -34), (32, -43)],
            [(24, -34), (18, -34)],
        ]:
            w.wire(p, 5.1, 0.87, GOLD, 1, n=6)
            w.wire(p, -5.1, 1.13, "!ED931B", 1, n=6)
        for a, b in [(64, 40), (68, 32), (42, 17), (21, -24), (48, -29)]:
            w.bead(a, b, 5.6, 1.5, IVORY, n=7, m=4)
            w.bead(a, b, -5.6, 1.75, IVORY, n=7, m=4)

    w.both(side)
    w.bead(0, 0, 5, 17, GOLD, ry=7, n=16, m=9)
    for r, c in [(14, "!FFE77E"), (11, "!E98B11"), (7, "!FFB21F")]:
        w.panel(oval(0, 0, r, r, n=6), 26 - r * 0.89, 2.25, c, 1, facets=True)
    return w


def strawberry():
    w = Wing("spool_04")
    crust = ".FFD9A4"
    w.two_sided_trim = (".FF5A83", IVORY)

    def side():
        for s in [1, -1]:
            p = [
                (7, 1),
                (21, 32),
                (40, 48),
                (66, 53),
                (78, 43),
                (78, 28),
                (73, 22),
                (74, 11),
                (63, 3),
                (39, -4),
            ]

            def scaled(f):
                return [
                    (7 + (x - 7) * f, s * z * f * (1 if s > 0 else 0.84)) for x, z in p
                ]

            w.panel(scaled(1), 0, 6, crust, 4)
            for face in (1, -1):
                w.panel(scaled(0.824), face * 5, 4, ".FF5A83", 4)
            # Place the front seeds clear of the hair and forearms.
            for x, z in [(53, 31), (54, 15), (40, 11), (38, 26)]:
                w.bead(
                    x,
                    s * z * (1 if s > 0 else 0.84),
                    -8.65,
                    2,
                    IVORY,
                    3.6,
                    1.7,
                    8,
                    5,
                    -41 * s,
                )
            w.flower(66, s * (31 if s > 0 else 25), -8.15, 6.6, IVORY, face=-1)
            for x, z in [(26, 15), (47, 31), (44, 11)]:
                w.bead(
                    x,
                    z * s * (1 if s > 0 else 0.84),
                    8.9,
                    2.25,
                    IVORY,
                    4,
                    1.55,
                    8,
                    5,
                    -41 * s,
                )
        for x, z, r in [(17, -2, 8), (24, 3, 5)]:
            w.bead(x, z - 5, 12, r, LEAF, r * 0.48, 3, angle=-43)
            w.flower(x, z, 15, r, IVORY)

    w.both(side)
    w.panel(
        [
            (0, 11),
            (14, 9),
            (17, 1),
            (11, -15),
            (0, -25),
            (-11, -15),
            (-17, 1),
            (-14, 9),
        ],
        12,
        10,
        "+F52C4E",
        4,
    )
    for x, z in [(-10, -2), (0, -4), (10, -2), (-5, -12), (5, -12), (0, -18)]:
        w.bead(x, z, 21, 1.27, "!FFE39C", 2, 1, 7, 5)
    for a in [-68, -34, 0, 34, 68]:
        w.drop(0, 15, 18 * sin(radians(a)), 16 - 14 * cos(radians(a)), 22, 4.1, LEAF)
    return w


def clover():
    w = Wing("spool_08", 0.995)
    w.two_sided_trim = ("*A6DA49", GOLD)

    def side():
        for s in [1, -1]:
            p = [
                (4, 0),
                (18, 33),
                (39, 53),
                (64, 55),
                (77, 42),
                (75, 22),
                (78, 8),
                (68, -3),
                (44, -5),
                (20, -2),
            ]
            p = [(x * (1 if s > 0 else 0.84), s * z) for x, z in p]
            w.panel(p, 0, 4, "*388F34", 4)
            w.wire(p, 1.6, 1.65, GOLD, 4, loop=True)
            w.wire(p, -1.65, 1.55, GOLD, 3, loop=True)
            # Two plump lobes with a caramel-gold midrib.
            for j, (x, z) in enumerate([(51, 43), (64, 18)]):
                if s < 0:
                    x -= 11
                w.drop(4, 3 * s, x, z * s, 6 + j * 2, 12, "*A6DA49", 0.43)
                w.drop(8, 3 * s, x + 4, z * s, -5 - j * 1.7, 11, "*A6DA49", 0.43)
                w.wire(
                    [(16, s * 6, 0.4), (x * 0.69, z * s * 0.7, 1), (x + 1, z * s, 0.1)],
                    -9.1 - j,
                    1,
                    PALE,
                    3,
                    6,
                )
                w.wire(
                    [
                        (6, 4 * s, 0.9),
                        (x * 0.67, z * s * 0.64, 0.75),
                        (x * 0.89, z * s * 0.9, 0.1),
                    ],
                    12 + j,
                    1,
                    PALE,
                    3,
                )
            for x, z in [(65, 38), (62, 42), (24, 35), (56, 7)]:
                w.bead(x if s > 0 else x - 11, s * z, 4, 1.36, PALE, n=6, m=4)
                w.bead(x if s > 0 else x - 11, s * z, -4, 1.56, PALE, n=6, m=4)

    w.both(side)
    for sx in [-1, 1]:
        for sz in [-1, 1]:
            for r, d, c in [(11, 16, GOLD), (9, 19, "+258B39")]:
                pts = heart(0, 0, r)
                w.panel(
                    [
                        (sx * (8 + 0.707 * (x + z)), sz * (8 + 0.707 * (z - x)))
                        for x, z in pts
                    ],
                    d,
                    3,
                    c,
                    3,
                )
    w.jewel(0, 0, 22, 3, 3, GOLD)
    return w


def seafoam():
    w = Wing("spool_14", 0.98)
    w.two_sided_trim = ("*97F1E5", "*72DAD9")

    def side():
        upper = [
            (4, -1),
            (14, 19),
            (30, 45),
            (51, 48),
            (54, 39),
            (41, 38),
            (45, 28),
            (56, 24),
            (73, 14),
            (68, -7),
            (45, -12),
        ]
        w.panel(upper, 0, 6, "*22B5C6", 4, (37, 12))
        w.panel(
            [(4, 2), (35, 1), (63, -7), (65, -28), (51, -45), (30, -42), (10, -22)],
            0,
            5,
            "*189CAE",
            4,
        )
        for face in (1, -1):
            w.wire(
                [
                    (12, 4, 3),
                    (23, 14, 6),
                    (25, 35, 6),
                    (43, 49, 4),
                    (58, 47, 5),
                    (58, 41, 4),
                    (54, 39, 2),
                ],
                face * 6,
                5,
                "*89E9DE",
                n=10,
            )
            w.wire(
                [
                    (11, 2, 4),
                    (32, 10, 6),
                    (54, 13, 6),
                    (70, 4, 7),
                    (67, -9, 6),
                    (59, -10, 5),
                    (58, -4, 2),
                ],
                face * 8,
                5,
                "*97F1E5",
                n=11,
            )
            w.wire(
                [
                    (7, -4, 4),
                    (29, -14, 6),
                    (51, -14, 6),
                    (64, -25, 6),
                    (56, -39, 6),
                    (38, -40, 6),
                    (32, -33, 6),
                    (39, -29, 2),
                ],
                face * 9,
                4,
                "*72DAD9",
                n=10,
            )
            for x, z, r in [
                (43, 26, 4.8),
                (31, 20, 3),
                (53, 20, 2),
                (22, -18, 3.4),
                (31, -25, 1.8),
                (50, -27, 3.5),
                (61, 12, 2.5),
            ]:
                if face > 0:
                    w.jewel(x, z, 10, r, r, "+D8FFFF")
                else:
                    w.bead(x, z, -9, r, "+D8FFFF", n=9, m=5)

    w.both(side)
    for i in range(-2, 3):
        t = i * 0.45
        w.drop(
            0,
            -19,
            23 * sin(t),
            -9 + 24 * cos(t),
            14 - abs(i) * 1.4,
            6.4,
            "+FFD095",
            0.88,
        )
    w.jewel(0, -17, 18, 6, 5, IVORY)
    return w


def lagoon():
    w = Wing("spool_20", 1.08)
    w.two_sided_trim = (GOLD, PALE)

    def side():
        upper = [
            (3, 1),
            (14, 28),
            (30, 51),
            (52, 65),
            (70, 66),
            (78, 58),
            (73, 43),
            (77, 30),
            (69, 18),
            (70, 10),
            (54, 0),
            (33, -1),
        ]
        lower = [
            (5, -4),
            (24, 1),
            (53, -1),
            (64, -15),
            (60, -28),
            (51, -31),
            (43, -45),
            (31, -44),
            (20, -49),
            (11, -32),
        ]
        for p in [upper, lower]:
            w.panel(p, 0, 5, "*50D5BE", 4)
            w.wire(p, 1, 2.55, GOLD, 4, loop=True, n=8)
            w.wire(p, -0.86, 1.4, PALE, 4, loop=True)
        for p in [
            [(5, 2), (25, 26), (52, 38), (72, 44)],
            [(7, 1), (39, 15), (53, 19), (69, 16)],
            [(27, 27), (40, 46), (54, 64)],
            [(6, -2), (24, -11), (39, -22), (45, -39)],
            [(6, -2), (21, -23), (30, -44)],
            [(18, -6), (40, -9), (54, -30)],
        ]:
            w.wire(p, 4.8, 1.2, PALE, n=7)
            w.wire(p, -4.85, 1.38, GOLD, n=7)
        for x, z in [(65, 52), (61, 47), (48, 27), (23, 36), (37, -18), (48, -15)]:
            w.bead(x, z, 5, 1.3, IVORY, n=7, m=4)
            w.bead(x, z, -5, 1.77, IVORY, n=7, m=4)
        w.wire(
            [
                (51, -30),
                (58, -41),
                (69, -52),
                (68, -59),
                (60, -59),
                (54, -49),
                (51, -30),
            ],
            2,
            2,
            GOLD,
        )
        w.bead(62, -53, 3, 4.2, "*59EEFF", 6, 4, angle=35)

    w.both(side)
    for r, y, c in [(13, 6, GOLD), (10, 9, "*00BFCC")]:
        w.panel([(0, 19 * r / 13), (r, 1), (0, -18 * r / 13), (-r, 1)], y, 5, c, 4)
    w.panel(star(0, 1, 6, 4, 0.4), 15, 1.5, IVORY, 2)
    return w


def jelly():
    w = Wing("spool_23", 0.99, 0.707, 0.89)

    def side():
        for j, (x, z, r, c) in enumerate(
            [
                (60, -43, 5, "*7CBDEF"),
                (25, -62, 7, "*B185E8"),
                (44, -56, 6, "*82DBF8"),
                (32, -46, 4, "*DF9AE9"),
            ]
        ):
            w.wire(
                [
                    (x - 6, 13, r),
                    (x + 3, -4, r + 1),
                    (x - 4, -20, r),
                    (x + 3, z + 14, r * 0.89),
                    (x - 4, z + 5, r * 0.61),
                    (x, z, 0.8),
                ],
                -6 + j * 2,
                r,
                c,
                n=10,
            )
            w.wire(
                [
                    (x - 6, 13),
                    (x + 3, -4),
                    (x - 4, -20),
                    (x + 3, z + 14, 1),
                    (x - 4, z + 5, 0.4),
                ],
                r - 7 + j * 2,
                1.35,
                "+E0E2FF",
            )
        for x, z, r in [
            (61, 5, 3),
            (64, 0, 3),
            (67, -6, 3),
            (70, -12, 3),
            (75, -16, 3.7),
            (81, -18, 3.8),
        ]:
            w.bead(x, z, 6, r, "+FFDCC4", n=8, m=5)
        cap = [
            (3, 9),
            (8, 28),
            (18, 46),
            (34, 54),
            (53, 51),
            (70, 34),
            (75, 17),
            (67, 3),
            (57, 10),
            (45, 6),
            (32, 12),
            (20, 6),
        ]
        w.panel(cap, 4, 14, "*B498FC", 5, (37, 26), 0.45)
        w.wire(cap[7:] + [cap[0]], -7, 1.7, "+FFD7EF")
        w.wire(
            [(40, 45, 0.21), (49, 42, 1.38), (57, 36, 1.27), (65, 26, 0.12)],
            -7.4,
            1,
            "+FFE9F0",
        )
        for x, z, r in [(48, 31, 5.4), (58, 22, 3.1), (41, 18, 2.9), (63, 16, 1.85)]:
            w.panel(star(x, z, r, 4, 0.42), -9.5, 1.4, IVORY, 1, facets=True)
        for x, z, r in [
            (21, 27, 2),
            (28, 22, 1.3),
            (47, 33, 3.6),
            (54, 19, 2),
            (61, 27, 1.5),
        ]:
            w.panel(star(x, z, r, 4, 0.49), 18, 1, IVORY, 1, facets=True)
        w.wire(cap[7:] + [cap[0]], 12, 2, "+FFD7EF")
        w.wire(
            [(17, 31, 0.3), (26, 44, 1.1), (39, 47, 1.4), (57, 37, 0.7), (65, 29, 0.1)],
            15,
            1,
            "+FFE9F0",
        )
        w.bead(26, 36, 18, 6, "+FFF0FC", 2.4, 1.55, 12, 6, 42)
        for a, b, r in [
            (15, 20, 2.4),
            (54, 33, 2.7),
            (57, 38, 1.5),
            (47, 15, 1.5),
            (31, 16, 2),
        ]:
            w.bead(a, b, 19, r, IVORY, n=7, m=4)

    w.both(side)
    w.jewel(0, 6, 11, 10, 10, "+FFEADA")
    return w


def maple():
    w = Wing("spool_26", 1, 0.725)
    w.two_sided_trim = (".FF7F15",)

    def side():
        for i, (x, z) in enumerate(
            [(38, -32), (66, -17), (81, 6), (70, 33), (45, 57), (27, 50)]
        ):
            w.drop(3, 1, x, z, i * 1.7, 13.6, ".DA2D26", 0.48, False)
            w.wire(
                [(4, 1, 1.55), (0.58 * x, 0.58 * z, 1.27), (x * 0.98, z * 0.98, 0.18)],
                i * 1.7 + 6.25,
                1,
                "F8752D",
                3,
                6,
            )
        for i, (x, z) in enumerate([(45, -19), (61, 7), (54, 40), (28, 33)]):
            w.drop(11, 0, x + 7, z, -4 - i * 1.4, 9.8, ".FF7F15", 0.45, False)
            w.wire(
                [(14, 0), (x * 0.74, z * 0.66, 1.51), (x + 4, z, 0.15)],
                -8 - i * 1.4,
                1,
                "!FFAA1A",
                3,
                6,
            )
            w.drop(3, 0, x, z, 13 + i * 1.5, 9, ".FF7F15", 0.49, False)
            w.drop(2, 1, x * 0.67, z * 0.67, 18 + i * 1.5, 5, "!FFAA1A", 0.4, False)
        w.wire([(1, 0), (8, 7), (18, 6), (19, -2), (13, -7), (3, -2)], 25, 2.4, GOLD)
        w.wire([(5, -4), (6, -18), (8, -33)], 20, 1.65, GOLD)
        w.bead(8, -28, 20, 4.1, GOLD)
        for j in [-1, 0, 1]:
            w.wire(
                [(8, -32, 1.5), (9 + 2 * j, -40, 3), (12 + 5 * j, -57, 2.5)],
                20,
                3,
                "BD1524",
            )

    w.both(side)
    w.jewel(0, 0, 22, 7, 8, "!E82028")
    return w


def blossom():
    w = Wing("spool_28")
    w.two_sided_trim = (".FFBACF", GOLD)

    def side():
        for s in [-1, 1]:
            for i, (x, z) in enumerate([(69, 13), (78, 35), (68, 54)]):
                if s < 0:
                    x *= 0.89
                w.drop(4, s * 2, x, s * z, i * 3, 12.4, ".FF819D", 0.64)
                w.drop(
                    8, s * 3, x * 0.87, s * z * 0.86, 7 + i * 3, 7.1, ".FFBACF", 0.38
                )
                u, v = x * 0.72, s * z * 0.73
                w.wire([(6, 0), (u * 0.54, v * 0.47), (u, v)], 15, 1.01, GOLD)
                w.bead(u, v, 15, 2.4, GOLD, n=8, m=5)
                w.drop(9, s * 3, x * 0.91, s * z * 0.91, -6.5 + i, 7.4, ".FFBACF", 0.43)
                u, v = x * 0.79, s * z * 0.81
                w.wire(
                    [(13, 0), (u * 0.68, v * 0.6), (u, v)], -9.4 + i, 0.98, GOLD, n=6
                )
                w.bead(u, v, -9.75 + i, 2.65, GOLD, n=8, m=5)
        for x, z in [(32, 19), (50, 20), (65, 39), (50, -21), (35, -28), (42, 22)]:
            w.bead(x, z, 15, 1.5, IVORY, n=7, m=5)

    w.both(side)
    w.flower(0, 0, 19, 20, ".FFA9B7")
    for j in range(7):
        a = j * TAU / 7
        w.bead(9 * cos(a), 9 * sin(a), 27, 1.5, GOLD, n=8, m=4)
    w.wire([(0, -14), (0, -31)], 20, 1.45, GOLD)
    for r, y, c in [(12, 20, GOLD), (9, 22, "*FA76A9")]:
        w.panel(
            [(0, -41 + r * 1.26), (r, -41), (0, -41 - r * 1.26), (-r, -41)],
            y,
            4,
            c,
            1,
            facets=True,
        )
    w.bead(-3, -38, 26, 2, IVORY, n=8, m=4)
    return w


def galaxy():
    w = Wing("spool_35", 1.035)
    w.two_sided_trim = (GOLD, "!F5A955")

    def side():
        for j, (x, z, width) in enumerate(
            [(54, -52, 11), (71, -34, 12), (69, -10, 11), (73, 15, 13), (78, 48, 13)]
        ):
            p = [
                (2, 0, 0.35 * width),
                (0.44 * x, 0.5 * z, width),
                (0.78 * x, 0.88 * z, width * 0.95),
                (0.953 * x, 0.985 * z, width * 0.59),
                (x, z, width * 0.12),
            ]
            w.wire(
                p,
                j * 2.95,
                width,
                ".512580" if j % 2 == 0 else ".7B489D",
                n=11,
                depth=0.48,
            )
            # Stitch both edges to the feather's own changing width.
            # The piping meets at the tip, with no parallel floating line.
            d = hypot(x, z)
            for side in (-1, 1):
                edge = [
                    (u + side * 0.964 * r * z / d, v - side * 0.964 * r * x / d)
                    for u, v, r in p
                ]
                w.wire(edge, j * 2.95, 1.31, "!F5A955", n=8, depth=1.86)
            for t, depth in [(0.61, 5.35), (0.77, 5.1), (0.9, 4.2)]:
                w.bead(t * x, (t + 0.065) * z, j * 2.95 - depth, 1.35, PALE, n=6, m=4)
            for t in [0.32, 0.49, 0.67, 0.86]:
                w.bead(t * x, (t + 0.06) * z, j * 2.95 + 5.6, 1.36, PALE, n=6, m=4)
        # The brooch sits behind the torso. Set a separate star into the
        # exposed part of each outer feather instead of copying that clasp.
        for x, z, y, r in [
            (59, 40, 5.35, 10.4),
            (64, -32, -3.25, 5.6),
            (64, 14, 1, 4.9),
            (49, -9, -1, 3.2),
        ]:
            w.panel(star(x, z, r, 4, 0.41), y, 3, GOLD, 1, facets=True)
            w.bead(x, z, y - 2.8, r * 0.22, IVORY, n=8, m=4)
        for x, z, r in [
            (46, 32, 12),
            (42, -33, 8),
            (22, 19, 3.8),
            (60, 13, 4),
            (57, -14, 2.9),
        ]:
            w.panel(star(x, z, r, 4, 0.39), 21, 3, GOLD, 1, facets=True)
            w.bead(x, z, 24, 0.21 * r, IVORY, n=7, m=4)

    w.both(side)
    moon(w, 0, 6, 22, 16)
    w.wire([(0, -7), (0, -29)], 19, 1.45, GOLD)
    w.panel(star(0, -30, 12, 4, 0.46), 20, 4, GOLD, 1, facets=True)
    return w


def specials():
    return [
        honey(),
        strawberry(),
        clover(),
        feathers("spool_11"),
        seafoam(),
        feathers("spool_16"),
        lagoon(),
        jelly(),
        maple(),
        blossom(),
        crystals("spool_32"),
        galaxy(),
        crystals("spool_39"),
    ]


if __name__ == "__main__":
    main()
