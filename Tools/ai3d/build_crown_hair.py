"""Sculpt the ribbon buns, high pony and flower chignon in the shared bind pose.

blender -b --factory-startup --python-exit-code 1 --python Tools/ai3d/build_crown_hair.py
For the wardrobe artwork, append -- --icons. To preview models use -- --dest <Heads>.
"""

import sys
from math import sin, cos, pi, sqrt
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import build_combed_hair as hair  # noqa: E402
from build_combed_hair import (  # noqa: E402
    PINK,
    LIGHT,
    GOLD,
    JADE,
    PEARL,
    CORAL,
    HONEY,
)

# Existing pack keys and item IDs are also used by inventory and cloud saves.
BUNS, PONY, UPDO = STYLES = ("head_double_buns", "head_high_pony", "head_maple_beret")


class Crown(hair.Coiffure):
    def __init__(self, name):
        super().__init__(name == BUNS)
        self.name = name
        self.swing = (1.375, 0.49)

    def mirror(self, s, points, *args, **kwargs):
        self.lock([(s * x, y, z, r) for x, y, z, r in points], *args, **kwargs)

    def fringe(self):
        # The pencil-thin ends follow the forehead rather than the iris plane.
        # The updo sweeps away from an off-centre part. The other two have
        # separate, softly staggered shorter sections across the brow.
        if self.name == UPDO:
            part = 0.083
            tips = [
                (-0.248, 1.021),
                (-0.223, 1.067),
                (-0.194, 1.104),
                (-0.159, 1.113),
                (-0.103, 1.111),
                (-0.052, 1.12),
                (0.184, 1.117),
                (0.227, 1.055),
            ]
            bends = [-0.22, -0.11, 0.03, 0.17, 0.29, 0.39, 0.66, 0.83]
        elif self.buns:
            part = -0.018
            tips = [
                (-0.225, 1.051),
                (-0.165, 1.119),
                (-0.116, 1.135),
                (-0.044, 1.109),
                (0.035, 1.142),
                (0.089, 1.11),
                (0.161, 1.135),
                (0.221, 1.052),
            ]
            bends = [-0.87, -0.63, -0.39, -0.11, 0.12, 0.34, 0.62, 0.86]
        else:
            part = -0.052
            tips = [
                (-0.233, 1.036),
                (-0.185, 1.076),
                (-0.143, 1.095),
                (-0.105, 1.13),
                (0.01, 1.105),
                (0.109, 1.101),
                (0.155, 1.116),
                (0.229, 1.043),
            ]
            bends = [-0.89, -0.67, -0.48, -0.28, -0.1, 0.17, 0.50, 0.8]
        for i, ((xend, zend), b) in enumerate(zip(tips, bends)):
            path = []
            for j, (r, z, w) in enumerate(
                [
                    (0.029, 1.446, 0.033),
                    (0.147, 1.418, 0.064),
                    (0.245, 1.344, 0.074),
                    (0.301, 1.245, 0.066),
                    (0.315, 1.185, 0.048),
                    (0.311, zend + 0.019, 0.028),
                    (0.305, zend, 0.002),
                ]
            ):
                t = j / 6
                x0 = part * (1 - t) ** 1.5
                x = x0 + r * sin(b)
                x += (xend - 0.305 * sin(b)) * t ** (2.4 if self.name == UPDO else 3.35)
                y = -sqrt(max(0.001, r * r - (x - x0) ** 2))
                if self.name == UPDO:
                    y -= max(0, i if i < 6 else 7 - i) * 0.006 * sin(pi * t * 0.83)
                    if j > 2 and i in (4, 5, 6):
                        w *= 0.72
                else:
                    y += (0.009 if i % 2 == 0 else -0.006) * t
                    if j == 5 and not self.buns:
                        w *= 0.65
                path.append((x, y, z + 0.006 * sin(pi * t) * cos(i * 2), w))
            self.lock(path, 0.54, 18, 12, axis=(cos(b), sin(b), 0), twist=0.13)
        if self.name == UPDO:
            self.lock(
                [
                    (0.091, -0.148, 1.411, 0.022),
                    (0.09, -0.265, 1.325, 0.047),
                    (0.045, -0.325, 1.221, 0.053),
                    (-0.036, -0.346, 1.155, 0.044),
                    (-0.118, -0.309, 1.131, 0.027),
                    (-0.18, -0.26, 1.136, 0.002),
                ],
                0.51,
                20,
                11,
                axis=(1, 0.18, 0),
            )
        else:
            s = 1 if self.buns else -1
            self.mirror(
                s,
                [
                    (0.038, -0.195, 1.38, 0.019),
                    (0.054, -0.289, 1.299, 0.034),
                    (0.053, -0.333, 1.198, 0.03),
                    (0.032, -0.336, 1.129, 0.019),
                    (-0.012, -0.312, 1.108, 0.001),
                ],
                0.55,
                15,
                9,
            )
        for s in (-1, 1):
            self.temple(s)

    def temple(self, s):
        # Open space below the ear. Small curls end clear of the neckline.
        if self.buns:
            strand = [
                (0.122, -0.14, 1.367, 0.045),
                (0.219, -0.185, 1.26, 0.063),
                (0.251, -0.18, 1.129, 0.057),
                (0.238, -0.196, 1.019, 0.047),
                (0.262, -0.191, 0.957, 0.03),
                (0.245, -0.179, 0.916, 0.016),
                (0.214, -0.162, 0.915, 0.002),
            ]
        elif self.name == PONY:
            strand = [
                (0.111, -0.149, 1.368, 0.045),
                (0.217, -0.186, 1.254, 0.069),
                (0.246, -0.193, 1.128, 0.057),
                (0.223, -0.205, 1.021, 0.043),
                (0.248, -0.182, 0.959, 0.032),
                (0.283, -0.138, 0.939, 0.017),
                (0.323, -0.101, 0.965, 0.002),
            ]
        else:
            strand = [
                (0.132, -0.151, 1.37, 0.025),
                (0.229, -0.198, 1.235, 0.055),
                (0.246, -0.193, 1.137, 0.038),
                (0.225, -0.203, 1.028, 0.032),
                (0.238, -0.187, 0.951, 0.028),
                (0.221, -0.181, 0.884, 0.019),
                (0.186, -0.155, 0.844, 0.008),
                (0.188, -0.152, 0.816, 0.001),
            ]
        self.mirror(s, strand, 0.8, 22, 10, axis=(0.68, s * 0.72, 0))
        self.mirror(
            s,
            [
                (0.171, -0.156, 1.327, 0.048),
                (0.224, -0.218, 1.21, 0.042),
                (0.206, -0.238, 1.108, 0.031),
                (0.181, -0.235, 1.039, 0.016),
                (0.158, -0.214, 1.025, 0.001),
            ],
            0.6,
            16,
            10,
            axis=(0.7, 0.71 * s, 0),
        )
        self.mirror(
            s,
            [
                (0.13, -0.03, 1.397, 0.052),
                (0.246, -0.092, 1.286, 0.069),
                (0.274, -0.122, 1.156, 0.058),
                (0.269, -0.106, 1.032, 0.052),
                (0.239, -0.075, 0.96, 0.012),
            ],
            0.75,
            16,
            10,
            axis=(0.44, 0.9 * s, 0),
        )
        # Sweep from the nape in a continuous spiral towards the tie.
        for k in range(5):
            path = []
            for i in range(10):
                t = i / 9
                a = 1.26 + k * 0.375 + 0.74 * t - 0.11 * sin(pi * t)
                p = 2.55 - 0.092 * k - 2.04 * t
                gain = sin(pi * t) ** 0.8
                r = (0.291 + 0.003 * sin(t * 6 + k)) * sin(p)
                x = r * sin(a)
                z = 1.148 + 0.32 * cos(p)
                path.append(
                    (x, 0.012 - r * cos(a), z, 0.013 + (0.057 - 0.004 * k) * gain)
                )
            self.mirror(
                s,
                path,
                0.52,
                17,
                10,
                axis=(cos(1.3 + k * 0.375), s * sin(1.3 + k * 0.375), 0),
            )

    def ribbon_buns(self, s):
        # A full, rolled bun with a crossover strand and a small grosgrain bow.
        self.gem(
            (s * 0.282, 0.04, 1.389),
            (0.154, 0.149, 0.15),
            n=30,
            rows=16,
            twist=1.29 * s,
        )
        for k in (-1, 0, 1):
            path = []
            for i in range(12):
                t = i / 11
                a = -1.23 + 3.86 * t
                u = 0.067 * k + 0.069 * sin(a - 0.31)
                r = sqrt(max(0.001, 0.142**2 - u * u)) * (
                    1 - 0.13 * max(0, sin(a)) ** 3
                )
                path.append(
                    (
                        0.282 + u,
                        0.04 - r * cos(a),
                        1.387 + r * sin(a),
                        0.009 + 0.037 * sin(pi * t),
                    )
                )
            self.mirror(s, path, 0.42, 22, 12, twist=-0.49 * s)
        self.mirror(
            s,
            [
                (0.216, 0.034, 1.31, 0.044),
                (0.268, -0.056, 1.308, 0.041),
                (0.356, -0.081, 1.33, 0.036),
                (0.427, -0.019, 1.369, 0.033),
                (0.417, 0.063, 1.42, 0.019),
                (0.36, 0.124, 1.421, 0.002),
            ],
            0.66,
            15,
            10,
            axis=(0, 0, 1),
        )
        x, z = 0.253, 1.365
        for k in (-1, 1):
            self.mirror(
                s,
                [
                    (x, -0.149, z, 0.017),
                    (x + k * 0.035, -0.160, z - k * 0.019, 0.03),
                    (x + k * 0.069, -0.15, z - k * 0.032, 0.043),
                    (x + k * 0.081, -0.126, z - k * 0.032, 0.037),
                    (x + k * 0.064, -0.089, z - k * 0.028, 0.016),
                ],
                0.67,
                12,
                10,
                PEARL,
                axis=(0.43 * s, 0, 0.9),
            )
            self.mirror(
                s,
                [
                    (x, -0.178, z, 0.005),
                    (x + k * 0.04, -0.179, z - k * 0.019, 0.006),
                    (x + k * 0.066, -0.177, z - k * 0.028, 0.001),
                ],
                0.6,
                7,
                7,
                LIGHT,
                axis=(0, 0, 1),
            )
        self.mirror(
            s,
            [
                (0.245, -0.126, 1.348, 0.018),
                (0.303, -0.129, 1.287, 0.026),
                (0.334, -0.108, 1.245, 0.02),
                (0.344, -0.072, 1.184, 0.03),
            ],
            0.4,
            12,
            9,
            PEARL,
        )
        self.gem((s * x, -0.17, z), (0.031, 0.026, 0.033), CORAL, 12, 7, roll=-0.42 * s)
        self.gem((s * x, -0.193, z), (0.017, 0.012, 0.017), HONEY)

    def high_pony(self):
        # A padded mint band sitting over the crown with a pale satin piping.
        for offset, w, col in [
            (0, 0.034, JADE),
            (-0.017, 0.006, PEARL),
            (0.017, 0.006, PEARL),
        ]:
            path = []
            for i in range(25):
                a = -1.77 + 3.54 * i / 24
                lift = 0.016 if offset else 0
                end = 1 - 0.44 * (abs(a) / 1.77) ** 7
                path.append(
                    (
                        (0.319 + 0.014 * cos(a) + lift * end) * sin(a),
                        -0.127 - 0.011 * cos(a) + offset,
                        1.111 + (0.36 + lift * end) * cos(a) - offset * 0.49,
                        w * end,
                    )
                )
            self.lock(path, 0.65 if col == JADE else 1, 46, 12, col, axis=(0, 1, -0.43))
        self.gem((0.049, 0.145, 1.458), (0.109, 0.104, 0.089), JADE, 20, 10)
        for i in range(9):
            a = pi * (i - 4) / 9
            self.gem(
                (0.049 + 0.103 * sin(a), 0.068, 1.451 + 0.082 * cos(a)),
                (0.022, 0.022, 0.024),
                PEARL if i % 2 == 0 else HONEY,
            )
        # Large arc and overlapping S-shaped ends. Vary curl length, thickness
        # and parting in depth. Only the free ends move with the lag bones.
        for k in [0, 1, -1, 2, -2]:
            path = [
                (0.055 + k * 0.008, 0.174, 1.457, 0.046),
                (0.128 + k * 0.032, 0.211, 1.532 - k * 0.018, 0.093),
                (0.221 + k * 0.035, 0.254, 1.512 - k * 0.027, 0.111),
                (0.303 + k * 0.044, 0.291, 1.432 - k * 0.021, 0.108),
                (0.338 + k * 0.045, 0.297, 1.306 + k * 0.01, 0.092),
                (0.35 + k * 0.04, 0.263, 1.175 + k * 0.047, 0.08),
                (0.39 + k * 0.019, 0.214, 1.091 + k * 0.069, 0.06),
                (0.46 + k * 0.003, 0.165, 1.079 + k * 0.071, 0.034),
                (0.51 - k * 0.004, 0.124, 1.118 + k * 0.057, 0.002),
            ]
            if k < 0:
                path[-3:] = [
                    (0.364 + 0.048 * k, 0.236, 1.00 + k * 0.053, 0.069),
                    (0.417 + 0.042 * k, 0.167, 0.954 + k * 0.038, 0.039),
                    (0.481 + 0.037 * k, 0.133, 0.986 + k * 0.033, 0.002),
                ]
            if k == 2:
                path[-3:] = [
                    (0.453, 0.192, 1.236, 0.041),
                    (0.485, 0.148, 1.227, 0.02),
                    (0.524, 0.117, 1.246, 0.002),
                ]
            if k:
                path = [
                    (x, y + sin(i * 0.6 + k) * w * 0.62, z, w * 0.66)
                    for i, (x, y, z, w) in enumerate(path)
                ]
            self.mobile.append(len(self.parts))
            self.lock(path, 0.87, 40, 14, axis=(0.8, -0.5, 0), twist=0.43 * k)
        # Pick up the colour of the tie on the band.
        self.bloom((-0.297, -0.179, 1.247), 0.036, PEARL)
        self.gem((-0.312, -0.162, 1.195), (0.014,) * 3, HONEY, 10, 6)

    def bloom(self, c, r, petal):
        x, y, z = c
        for i in range(5):
            a = 2 * pi * i / 5 + 0.2
            self.gem(
                (x + cos(a) * 0.55 * r, y - 0.004, z + sin(a) * 0.55 * r),
                (0.53 * r, 0.26 * r, 0.395 * r),
                petal,
                10,
                6,
                roll=a,
            )
        self.gem((x, y - 0.017, z), (0.315 * r,) * 3, GOLD, 10, 6)
        self.gem((x, y - 0.028, z + 0.003), (0.182 * r,) * 3, HONEY, 8, 5)

    def chignon(self):
        # Keep the knot compact enough for the top screen safe area.
        self.gem((0, 0.094, 1.509), (0.166, 0.149, 0.155), n=30, rows=18, twist=-1.04)
        for k in range(-2, 3):
            path = []
            for j in range(15):
                a = -1.08 + j * 0.31
                u = 0.055 * k + 0.066 * sin(a + 0.3)
                r = sqrt(max(0.001, 0.144**2 - (0.87 * u) ** 2)) * (
                    1 - 0.13 * max(0, sin(a)) ** 3
                )
                path.append(
                    (
                        u,
                        0.094 - r * cos(a),
                        1.502 + r * sin(a),
                        0.012 + 0.033 * sin(pi * j / 14),
                    )
                )
            self.lock(path, 0.54, 28, 12, twist=0.31 * k)
        # Wrap a tapered strand diagonally across the knot.
        for k in range(2):
            path = []
            for i in range(21):
                a = -pi * 0.85 + i * pi * 0.101
                r = 0.161 - 0.019 * k
                path.append(
                    (
                        r * sin(a),
                        0.094 - r * 0.91 * cos(a),
                        1.491 + 0.047 * sin(a) - 0.043 * k,
                        0.042 - 0.014 * k,
                    )
                )
            self.lock(path, 0.7, 40, 11, axis=(0, 0, 1))
        for i in range(12):
            a = 1.08 + i * 0.207
            self.gem(
                (0.169 * sin(a), 0.094 - 0.15 * cos(a), 1.45 + 0.042 * sin(a)),
                (0.0135,) * 3,
                PEARL,
            )
        # A pearl spray, two small blossoms and gold leaves to one side.
        for x0, z0, x1, z1, col in [
            (0.115, 1.478, 0.006, 1.517, PEARL),
            (0.137, 1.462, 0.235, 1.503, HONEY),
            (0.144, 1.465, 0.193, 1.568, PEARL),
        ]:
            self.lock(
                [
                    (x0, -0.111, z0, 0.005),
                    ((x0 + x1) * 0.5, -0.11, (z0 + z1) * 0.5, 0.005),
                    (x1, -0.1, z1, 0.003),
                ],
                1,
                8,
                6,
                GOLD,
            )
            self.gem((x1, -0.1, z1), (0.014,) * 3, col)
        for x, z, a in [
            (0.177, 1.502, 0.79),
            (0.129, 1.53, 1.27),
            (0.198, 1.433, -0.12),
            (0.068, 1.492, 2.28),
        ]:
            self.gem((x, -0.116, z), (0.042, 0.013, 0.015), HONEY, 9, 6, roll=a)
        self.bloom((0.113, -0.131, 1.485), 0.064, PEARL)
        self.bloom((0.177, -0.138, 1.449), 0.045, PINK)
        for i in range(6):
            self.gem(
                (0.052 - 0.034 * i, -0.087 + 0.009 * i, 1.466 - 0.002 * i * i),
                (0.012 if i % 2 else 0.015,) * 3,
                PEARL,
            )
        self.gem((0, 0.07, 1.431), (0.154, 0.166, 0.069), n=22, rows=9, twist=-0.75)
        # Anchor the decoration in the twist when viewed in profile.
        self.lock(
            [
                (0.144, 0.061, 1.48, 0.023),
                (0.146, -0.043, 1.473, 0.032),
                (0.119, -0.104, 1.462, 0.014),
            ],
            0.95,
            12,
            9,
        )

    def build(self):
        self.crown()
        self.fringe()
        if self.buns:
            for side in (-1, 1):
                self.ribbon_buns(side)
        elif self.name == PONY:
            self.high_pony()
        else:
            self.chignon()
        return self.parts


if __name__ == "__main__":
    if "--icons" in sys.argv:
        from render_crown_icons import render, SHEET

        render(STYLES, Crown, hair, SHEET / "sculpted")
    else:
        dest = (
            Path(sys.argv[sys.argv.index("--dest") + 1])
            if "--dest" in sys.argv
            else hair.face.ART_HEADS
        )
        hair.main(dest, STYLES, Crown)
